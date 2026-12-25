// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Runtime.InteropServices;
using SherpaOnnx;

namespace GameMate;

public sealed record VoiceChoice(string Id, string Name, string Explain, Piece Pack, int Number);

/// <summary>Speaking and listening. Both run on this PC; no sound is ever sent anywhere.</summary>
public sealed class Speech : IDisposable
{
    public static readonly IReadOnlyList<VoiceChoice> Voices =
    [
        new("jasper", "Jasper", "man, quick", Pieces.Voice, 0), new("bella", "Bella", "woman, quick", Pieces.Voice, 1),
        new("bruno", "Bruno", "man, quick", Pieces.Voice, 2), new("luna", "Luna", "woman, quick", Pieces.Voice, 3),
        new("hugo", "Hugo", "man, quick", Pieces.Voice, 4), new("rosie", "Rosie", "woman, quick", Pieces.Voice, 5),
        new("leo", "Leo", "man, quick", Pieces.Voice, 6), new("kiki", "Kiki", "woman, quick", Pieces.Voice, 7),
        new("george", "George", "British man, needs a fast PC", Pieces.British, 9), new("lewis", "Lewis", "British man, needs a fast PC", Pieces.British, 10),
        new("emma", "Emma", "British woman, needs a fast PC", Pieces.British, 7), new("isabella", "Isabella", "British woman, needs a fast PC", Pieces.British, 8),
    ];
    public static VoiceChoice Find(string id) => Voices.FirstOrDefault(v => v.Id == id) ?? Voices[0];

    readonly Lock speaking = new(), hearing = new(); OfflineTts? tts; Piece? loaded; OfflineRecognizer? ears;
    static int Threads => Math.Clamp(Environment.ProcessorCount / 4, 2, 4);      // leaves the rest of the processor for the game

    volatile bool voiceReady, earsReady;
    public bool Ready => voiceReady && earsReady;
    static bool library;
    static readonly Lock libraryGate = new();
    /// <summary>Loads our own copy of the speech library first. Windows ships an older file with the same name, and a failed load must not take the app down.</summary>
    static void LoadLibrary()
    {
        lock (libraryGate)
        {
            if (library) return;
            var home = typeof(OfflineTts).Assembly;
            if (!NativeLibrary.TryLoad("onnxruntime", home, null, out _) || !NativeLibrary.TryLoad("sherpa-onnx-c-api", home, null, out _))
                throw new FriendlyException("My voice will not start on this PC. I can still write my answers.");
            library = true;
        }
    }

    public void LoadVoice(string id)
    {
        lock (speaking)
        {
            var pack = Find(id).Pack; if (pack.Ready() is null) pack = Pieces.Voice;
            if (loaded == pack) return;
            var model = pack.Ready() ?? throw new FriendlyException("My voice is not downloaded yet."); var dir = Path.GetDirectoryName(model)!;
            string voices = Path.Combine(dir, "voices.bin"), tokens = Path.Combine(dir, "tokens.txt"), data = Path.Combine(dir, "espeak-ng-data");
            LoadLibrary(); var c = new OfflineTtsConfig(); c.Model.NumThreads = Threads; c.Model.Provider = "cpu";
            if (pack == Pieces.British) { c.Model.Kokoro.Model = model; c.Model.Kokoro.Voices = voices; c.Model.Kokoro.Tokens = tokens; c.Model.Kokoro.DataDir = data; }
            else { c.Model.Kitten.Model = model; c.Model.Kitten.Voices = voices; c.Model.Kitten.Tokens = tokens; c.Model.Kitten.DataDir = data; }
            var next = new OfflineTts(c);
            try
            {
                var v = Find(id);
                var warm = next.Generate("Ready.", 1, v.Pack == pack ? v.Number : 0);
                try
                {
                    if (warm.NumSamples <= 0) throw new FriendlyException("My voice did not start. Try again.");
                }
                finally { warm.Dispose(); }
            }
            catch { next.Dispose(); throw; }
            tts?.Dispose();
            tts = next;
            loaded = pack;
            voiceReady = true;
        }
    }

    public void LoadEars()
    {
        lock (hearing)
        {
            if (ears is not null) return;
            var dir = Path.GetDirectoryName(Pieces.Ears.Ready() ?? throw new FriendlyException("My ears are not downloaded yet."))!;
            LoadLibrary(); var c = new OfflineRecognizerConfig();
            c.ModelConfig.Moonshine.Encoder = Path.Combine(dir, "encoder_model.ort"); c.ModelConfig.Moonshine.MergedDecoder = Path.Combine(dir, "decoder_model_merged.ort");
            c.ModelConfig.Tokens = Path.Combine(dir, "tokens.txt"); c.ModelConfig.NumThreads = Threads; c.ModelConfig.Provider = "cpu";
            ears = new OfflineRecognizer(c);
            try { Hear(new float[16000]); earsReady = true; }
            catch { ears.Dispose(); ears = null; throw; }
        }
    }

    /// <summary>Turns one spoken phrase into sound, without the silence at the ends.</summary>
    public (float[] Samples, int Rate) Say(string text, string voice, double speed, CancellationToken stop = default)
    {
        lock (speaking)
        {
            stop.ThrowIfCancellationRequested();
            LoadVoice(voice); var v = Find(voice);
            stop.ThrowIfCancellationRequested();
            var a = tts!.Generate(text, (float)Math.Clamp(speed, .6, 1.6), v.Pack == loaded ? v.Number : 0);
            float[] s; int rate;
            try
            {
                stop.ThrowIfCancellationRequested();
                s = a.Samples ?? [];
                rate = a.SampleRate;
            }
            finally { a.Dispose(); } // release the native buffer as soon as the samples are copied
            int first = Array.FindIndex(s, x => Math.Abs(x) > .01f), last = Array.FindLastIndex(s, x => Math.Abs(x) > .01f);
            if (first < 0 || rate <= 0) return ([], 24000);
            first = Math.Max(0, first - rate / 50); last = Math.Min(s.Length, last + rate / 8); return (s[first..last], rate);
        }
    }

    /// <summary>Turns 16 kHz sound into words. Returns "" when nothing was said.</summary>
    public string Hear(float[] samples)
    {
        lock (hearing)
        {
            if (ears is null) LoadEars();
            if (samples.Length < 16000 / 4) return "";
            using var s = ears!.CreateStream(); s.AcceptWaveform(16000, samples); ears.Decode(s); return s.Result.Text.Trim();
        }
    }

    public void Dispose()
    {
        lock (speaking) { voiceReady = false; tts?.Dispose(); tts = null; loaded = null; }
        lock (hearing) { earsReady = false; ears?.Dispose(); ears = null; }
    }
}
