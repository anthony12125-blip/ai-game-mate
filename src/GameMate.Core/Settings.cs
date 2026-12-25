// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameMate;

/// <summary>Everything the player can change. Saved as settings.json; API keys are encrypted for this Windows user.</summary>
public sealed class Settings
{
    // Each request takes one immutable copy. Changing any destination or permission
    // also invalidates a button press already in progress.
    public event Action? ConnectionChanged;
    readonly Lock sync = new();
    string brain = "", address = "";
    bool pictures = true, fast;

    void Change<T>(ref T field, T next)
    {
        lock (sync)
        {
            if (EqualityComparer<T>.Default.Equals(field, next)) return;
            field = next;
        }
        ConnectionChanged?.Invoke();
    }

    public string Brain { get => brain; set => Change(ref brain, value ?? ""); }
    public ConcurrentDictionary<string, string> Models { get; set; } = [];             // brain id -> model
    public ConcurrentDictionary<string, string> LockedKeys { get; set; } = [];         // brain id -> encrypted key
    public string CustomAddress
    {
        get => address;
        set => Change(ref address, NormalizeAddress(value));
    }

    static string NormalizeAddress(string? value)
    {
        var trimmed = value?.Trim().TrimEnd('/') ?? "";
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"
            ? uri.AbsoluteUri.TrimEnd('/') : trimmed;
    }
    public bool FastLane { get => fast; set => Change(ref fast, value); }                                       // ChatGPT only: quicker, uses the plan faster

    // Button. 0x77 is F8.
    public int ButtonCode { get; set; } = 0x77;
    public string ButtonName { get; set; } = "F8";

    // Voice
    public string Voice { get; set; } = "jasper";
    public double Speed { get; set; } = 1.0;
    public double Volume { get; set; } = 1.0;
    public int Microphone { get; set; } = -1;                                // -1 = whatever Windows uses

    // Personality
    public string Personality { get; set; } = "buddy";
    public string OwnPersonality { get; set; } = "";

    // Look
    public string Color { get; set; } = "#FF7A1A";
    public double Size { get; set; } = 220;
    public double X { get; set; } = double.NaN;
    public double Y { get; set; } = double.NaN;
    public bool AlwaysFloating { get; set; } = true;
    public string Picture { get; set; } = "";
    public string TalkingPicture { get; set; } = "";

    public bool ShowWords { get; set; } = true;

    public bool Welcomed { get; set; }
    public bool SendPicture { get => pictures; set => Change(ref pictures, value); }

    public void ReplacePicture(string file)
    {
        Picture = file;
        TalkingPicture = "";
    }

    static double Bound(double value, double min, double max, double fallback)
        => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    Settings Validate()
    {
        Models ??= [];
        LockedKeys ??= [];
        // Older versions did not record which service a custom key belonged to.
        LockedKeys.TryRemove("custom", out _);
        Voice = Speech.Find(Voice).Id;
        Personality ??= "buddy";
        OwnPersonality ??= "";
        Picture ??= "";
        if (Picture.Length == 0) TalkingPicture = "";
        TalkingPicture ??= "";
        if (Color is not { Length: 7 } || Color[0] != '#' || !Color.Skip(1).All(Uri.IsHexDigit)) Color = "#FF7A1A";
        Size = Bound(Size, 110, 420, 220);
        Speed = Bound(Speed, .7, 1.5, 1);
        Volume = Bound(Volume, .1, 1.5, 1);
        if (!double.IsFinite(X)) X = double.NaN;
        if (!double.IsFinite(Y)) Y = double.NaN;
        if (Microphone < -1) Microphone = -1;
        if (string.IsNullOrWhiteSpace(ButtonName) || ButtonCode is < 4 or > 0x1FFFF or (>= 0xFF and <= 0x10000))
            (ButtonCode, ButtonName) = (0x77, "F8");
        return this;
    }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static Settings Load()
    {
        try { if (File.Exists(Paths.SettingsFile)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Paths.SettingsFile), Json)?.Validate() ?? new(); }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Error("settings could not be read", e);
            try { File.Copy(Paths.SettingsFile, Paths.SettingsFile + ".broken", true); } catch (IOException) { }
        }
        return new();
    }

    public void Save()
    {
        var tmp = Paths.SettingsFile + ".new";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, Paths.SettingsFile, true);
    }

    // Binding includes the path as two services can share a host.
    string Slot(string id) => id == "custom" ? "custom-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address))) : id;

    public BrainConfig Connection()
    {
        lock (sync) return new(brain, Model(brain), LockedKeys.GetValueOrDefault(Slot(brain)) ?? "",
            brain == "custom" ? address : "", fast, pictures);
    }

    public string Key(string id) => Unlock(LockedKeys.GetValueOrDefault(Slot(id)));
    internal static string Unlock(string? locked)
    {
        if (string.IsNullOrEmpty(locked)) return "";
        try
        {
            var b = Convert.FromBase64String(locked);
            return Encoding.UTF8.GetString(OperatingSystem.IsWindows() ? ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser) : b);
        }
        catch (Exception e) when (e is CryptographicException or FormatException) { return ""; }   // copied from another PC: ask again
    }

    public void SetKey(string brain, string key)
    {
        key = key.Trim();
        lock (sync)
        {
            var slot = Slot(brain);
            if (key.Length == 0) LockedKeys.TryRemove(slot, out _);
            else
            {
                if (brain == "custom") OpenAiStyleBrain.ValidateAddress(address, true);
                var b = Encoding.UTF8.GetBytes(key);
                LockedKeys[slot] = Convert.ToBase64String(OperatingSystem.IsWindows() ? ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser) : b);
            }
        }
        ConnectionChanged?.Invoke();
    }

    public string Model(string brain) => Models.GetValueOrDefault(brain) ?? "";
}
