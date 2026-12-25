// AI Game Mate. Idea and design by AI Empanada. Code written 100% by Claude.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameMate;

/// <summary>Everything the player can change. Saved as settings.json; API keys are encrypted for this Windows user.</summary>
public sealed class Settings
{
    // Brain
    public string Brain { get; set; } = "";                                  // an id from BrainCatalog; empty = not chosen yet
    public Dictionary<string, string> Models { get; set; } = [];             // brain id -> model
    public Dictionary<string, string> LockedKeys { get; set; } = [];         // brain id -> encrypted key
    public string CustomAddress { get; set; } = "";
    public bool FastLane { get; set; }                                       // ChatGPT only: quicker, uses the plan faster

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
    public bool SendPicture { get; set; } = true;

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static Settings Load()
    {
        try { if (File.Exists(Paths.SettingsFile)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Paths.SettingsFile), Json) ?? new(); }
        catch (Exception e) when (e is JsonException or IOException)
        {
            Log.Write("settings could not be read, starting fresh: " + e.Message);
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

    public string Key(string brain)
    {
        if (!LockedKeys.TryGetValue(brain, out var locked) || locked.Length == 0) return "";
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
        if (key.Length == 0) { LockedKeys.Remove(brain); return; }
        var b = Encoding.UTF8.GetBytes(key);
        LockedKeys[brain] = Convert.ToBase64String(OperatingSystem.IsWindows() ? ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser) : b);
    }

    public string Model(string brain) => Models.GetValueOrDefault(brain, "");
}
