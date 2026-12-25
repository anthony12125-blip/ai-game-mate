// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Diagnostics;
using System.Threading.Channels;

namespace GameMate.App;

enum Mood { Quiet, Listening, Looking, Thinking, Talking }

/// <summary>
/// The whole idea in one place: press, look, listen, think, talk. Nothing here runs unless the player presses the button.
/// A new press always stops the old answer.
/// </summary>
sealed class Engine : IAsyncDisposable
{
    public const double HoldAfter = .35;                       // seconds before a press counts as holding
    public Settings Settings { get; } = Settings.Load();
    public Speech Speech { get; } = new();
    public Mic Mic { get; } = new();
    public Speaker Speaker { get; } = new();
    public PushButton Button { get; }
    public nint OwnWindow { get; set; }                        // the avatar, so it can be left out of pictures
    public Mood Mood { get; private set; }
    public string Words { get; private set; } = "";
    public string Game { get; private set; } = "";
    public string LastTiming { get; private set; } = "";
    public string Captions => Settings.ShowWords || forceCaptions ? Words : "";
    public bool Busy
    {
        get { lock (gate) return busy; }
        set
        {
            lock (gate)
            {
                busy = value;
                if (busy) Hush();
            }
        }
    }
    public event Action? Changed;
    public event Action? Answered;

    readonly Lock gate = new();
    CancellationTokenSource current = new();
    sealed record Press(long Started, BrainConfig Config, Task<Look> Capture, bool MicOpen);
    Press? press;
    bool busy, disposed;
    volatile bool forceCaptions;
    IBrain? brain;
    BrainConfig? brainMadeFor;

    public Engine()
    {
        Paths.CleanLegacyCaptures();
        Settings.ConnectionChanged += Hush;
        Button = new(Settings.ButtonCode);
        Button.Down += OnDown;
        Button.Up += OnUp;
    }

    void Set(Mood mood, CancellationToken stop, string words = "", bool captions = false)
    {
        lock (gate)
        {
            stop.ThrowIfCancellationRequested();
            Mood = mood;
            Words = words;
            forceCaptions = captions;
            Changed?.Invoke();
        }
    }

    // Called under gate. Dropping the press also consumes its eventual key-up.
    CancellationToken Fresh()
    {
        current.Cancel();
        current = new();
        if (press is not null) { press = null; Mic.Close(); }
        return current.Token;
    }

    void OnDown()
    {
        lock (gate)
        {
            if (busy || disposed || press is not null) return;
            if (Mood != Mood.Quiet) { Hush(); return; }
            var stop = Fresh();
            var config = Settings.Connection();
            var started = Stopwatch.GetTimestamp();
            var capture = Task.Run(() => ScreenGrabber.Take(config.SendPicture, OwnWindow), stop);
            var opened = false;
            try { Mic.Open(Settings.Microphone); opened = true; }
            catch (FriendlyException e) { Log.Error("opening microphone", e); }
            press = new(started, config, capture, opened);
            if (opened) _ = ShowListening(stop);
        }
    }

    async Task ShowListening(CancellationToken stop)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(HoldAfter), stop);
            lock (gate) if (press is not null) Set(Mood.Listening, stop);
        }
        catch (OperationCanceledException) { }
    }

    void OnUp()
    {
        lock (gate)
        {
            if (press is not { } held) return;
            press = null;
            var talked = held.MicOpen && Stopwatch.GetElapsedTime(held.Started).TotalSeconds > HoldAfter;
            var sound = Mic.Close();
            var stop = current.Token;
            if (held.Config != Settings.Connection()) { Hush(); return; }
            Set(talked ? Mood.Thinking : Mood.Looking, stop);
            _ = Task.Run(() => Answer(talked ? sound : [], held, stop));
        }
    }

    async Task Answer(float[] sound, Press held, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew(); double first = 0; var said = new List<string>();
        try
        {
            stop.ThrowIfCancellationRequested();
            var asked = sound.Length > 0 && Pieces.Ears.Ready() is not null ? Speech.Hear(sound) : "";
            if (sound.Length > 0 && asked.Length == 0) Log.Write("held the button, but no words were heard"); var heardAt = clock.Elapsed.TotalSeconds;
            var seen = await held.Capture; stop.ThrowIfCancellationRequested(); Game = seen.Game;
            if (seen.Black && asked.Length == 0) throw new FriendlyException("I only see a black screen. Set your game to borderless window in its video settings, and I will be able to see it.");
            var memory = new GameMemory(seen.Game, held.Config.HistoryScope);
            var persona = Personalities.Persona(Settings);
            var b = await Brain(held.Config, stop);
            var jpeg = held.Config.SendPicture ? seen.Jpeg : null;
            var question = new Question(persona, memory.Ask(asked, jpeg is not null), jpeg);
            stop.ThrowIfCancellationRequested();
            if (Settings.Connection() != held.Config) { Set(Mood.Quiet, stop); return; }
            await foreach (var (text, samples, rate) in Prepare(Sentences.Split(b.Ask(question, stop), stop), stop))
            {
                if (first == 0) first = clock.Elapsed.TotalSeconds;
                said.Add(text); await PlayOrShow(text, samples, rate, stop);
            }
            if (said.Count == 0) throw new FriendlyException("I got an empty answer. Try again, or pick another model.");
            stop.ThrowIfCancellationRequested();
            memory.Learn(asked, string.Join(' ', said));
            LastTiming = $"Heard you in {heardAt:0.0} s, first word after {first:0.0} s."; Log.Write($"answered: hear {heardAt:0.0}s, first word {first:0.0}s, all {clock.Elapsed.TotalSeconds:0.0}s, picture {seen.Jpeg?.Length / 1024 ?? 0} KB");
            Set(Mood.Quiet, stop); Answered?.Invoke();
            try { await b.WarmUp(persona, stop); }
            catch (Exception e) when (e is not OperationCanceledException) { Log.Error("preparing next conversation", e); }   // get the next conversation ready while the player plays
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (OperationCanceledException) { await Say("The AI took too long to answer. Try again.", stop); }
        catch (FriendlyException e) { Log.Error("answer", e); await Say(e.Message, stop); }
        catch (Exception e) { Log.Error("unexpected answer error", e); await Say("Sorry, I lost my train of thought. Try again.", stop); }
    }

    /// <summary>Makes the sound for the next sentence while the current one is still playing.</summary>
    async IAsyncEnumerable<(string, float[], int)> Prepare(IAsyncEnumerable<string> sentences, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken stop)
    {
        var ready = Channel.CreateBounded<(string, float[], int)>(2);
        var work = Task.Run(async () =>
        {
            try
            {
                stop.ThrowIfCancellationRequested();
                await foreach (var s in sentences.WithCancellation(stop))
                {
                    stop.ThrowIfCancellationRequested();
                    var (a, r) = Voice(s);
                    await ready.Writer.WriteAsync((s, a, r), stop);
                }
                ready.Writer.Complete();
            }
            catch (Exception e) { ready.Writer.Complete(e); }
        }, CancellationToken.None);
        await foreach (var x in ready.Reader.ReadAllAsync(stop)) yield return x;
        await work;
    }

    (float[], int) Voice(string s)
    {
        if (Pieces.Voice.Ready() is null) return ([], 0);
        try { return Speech.Say(s, Settings.Voice, Settings.Speed); }
        catch (Exception e) { Log.Error("voice", e); return ([], 0); }      // the words still show up on screen
    }

    internal async Task PlayOrShow(string text, float[] samples, int rate, CancellationToken stop)
    {
        Set(Mood.Talking, stop, text, samples.Length == 0);
        if (samples.Length > 0)
        {
            try { await Speaker.Play(samples, rate, Settings.Volume, stop); return; }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log.Error("speaker", e);
                Set(Mood.Talking, stop, text, true);
            }
        }
        await Task.Delay(TimeSpan.FromSeconds(1.2 + text.Length * .045), stop);     // no voice yet: leave the words up long enough to read
    }

    /// <summary>Says something the app wrote itself, such as an explanation. Never uses the AI.</summary>
    public Task Tell(string text)
    {
        lock (gate)
        {
            var stop = Fresh();
            Set(Mood.Thinking, stop);
            return Say(text, stop);
        }
    }

    async Task Say(string text, CancellationToken stop)
    {
        try
        {
            async IAsyncEnumerable<string> One() { yield return text; await Task.CompletedTask; }
            await foreach (var (t, a, r) in Prepare(Sentences.Split(One(), stop), stop)) await PlayOrShow(t, a, r, stop);
            Set(Mood.Quiet, stop);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Log.Error("speaking", e);
            try { Set(Mood.Talking, stop, text, true); await Task.Delay(5000, stop); Set(Mood.Quiet, stop); }
            catch (OperationCanceledException) { }
        }
    }

    public void Hush() { lock (gate) Set(Mood.Quiet, Fresh()); }

    readonly SemaphoreSlim making = new(1, 1);
    /// <summary>The chosen AI. Made again whenever the choice, key or model changes.</summary>
    public Task<IBrain> Brain(CancellationToken stop) => Brain(Settings.Connection(), stop);

    async Task<IBrain> Brain(BrainConfig now, CancellationToken stop)
    {
        await making.WaitAsync(stop);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            stop.ThrowIfCancellationRequested();
            // A picture permission change cancels a turn but need not restart sign-in.
            now = now with { SendPicture = false };
            if (brain is not null && now == brainMadeFor) return brain;
            if (brain is not null) await brain.DisposeAsync();
            brain = null; stop.ThrowIfCancellationRequested(); brain = BrainCatalog.Create(now); brainMadeFor = now; return brain;
        }
        finally { making.Release(); }
    }

    /// <summary>Loads the slow things in the background, so the first question is quick.</summary>
    public Task WarmUp() => Task.Run(async () =>
    {
        try { if (Pieces.Voice.Ready() is not null) Speech.LoadVoice(Settings.Voice); if (Pieces.Ears.Ready() is not null) Speech.LoadEars(); }
        catch (Exception e) { Log.Error("voice warm-up", e); }
        try { if (Settings.Brain.Length > 0) await (await Brain(default)).WarmUp(Personalities.Persona(Settings), default); }
        catch (Exception e) { Log.Error("brain warm-up", e); }
    });

    public async ValueTask DisposeAsync()
    {
        Button.Dispose();
        Settings.ConnectionChanged -= Hush;
        lock (gate) { disposed = true; Fresh(); Mic.Close(); }
        await making.WaitAsync();
        try { if (brain is not null) await brain.DisposeAsync(); }
        finally { making.Release(); }
        Speech.Dispose();
    }
}
