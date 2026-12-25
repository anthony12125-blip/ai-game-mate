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
    public Speaker Speaker { get; }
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

    readonly Func<string, CancellationToken, (float[], int)> synthesize;

    public Engine(Func<string, CancellationToken, (float[], int)>? synthesize = null, Speaker? speaker = null)
    {
        this.synthesize = synthesize ?? Voice;
        Speaker = speaker ?? new();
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
            var clock = Stopwatch.StartNew();
            var sound = Mic.Close();
            var stop = current.Token;
            if (held.Config != Settings.Connection()) { Hush(); return; }
            Set(talked ? Mood.Thinking : Mood.Looking, stop);
            _ = Task.Run(() => Answer(talked ? sound : [], held, clock, stop));
        }
    }

    async Task Answer(float[] sound, Press held, Stopwatch clock, CancellationToken stop)
    {
        double phraseAt = 0, first = 0;
        bool audible = false;
        try
        {
            stop.ThrowIfCancellationRequested();
            var asked = sound.Length > 0 && Pieces.Ears.Ready() is not null ? Speech.Hear(sound) : "";
            if (sound.Length > 0 && asked.Length == 0) Log.Write("held the button, but no words were heard");
            var heardAt = clock.Elapsed.TotalSeconds;
            var seen = await held.Capture; stop.ThrowIfCancellationRequested(); Game = seen.Game;
            if (seen.Black && asked.Length == 0) throw new FriendlyException("I only see a black screen. Set your game to borderless window in its video settings, and I will be able to see it.");
            var memory = new GameMemory(seen.Game, held.Config.HistoryScope);
            var persona = Personalities.Persona(Settings);
            var b = await Brain(held.Config, stop);
            var jpeg = held.Config.SendPicture ? seen.Jpeg : null;
            var question = new Question(persona, memory.Ask(asked, jpeg is not null), jpeg);
            stop.ThrowIfCancellationRequested();
            if (Settings.Connection() != held.Config) { Set(Mood.Quiet, stop); return; }
            var sentAt = clock.Elapsed.TotalSeconds;
            var said = await Speak(b.Ask(question, stop), stop,
                () => phraseAt = clock.Elapsed.TotalSeconds,
                audio => { first = clock.Elapsed.TotalSeconds; audible = audio; });
            if (said.Count == 0) throw new FriendlyException("I got an empty answer. Try again, or pick another model.");
            stop.ThrowIfCancellationRequested();
            memory.Learn(asked, string.Join(' ', said));
            var output = audible ? "Playback" : "Captions";
            LastTiming = $"{output} in {first:0.00} s. Input {heardAt:0.00} s, setup {sentAt-heardAt:0.00} s, AI {phraseAt-sentAt:0.00} s, voice {first-phraseAt:0.00} s.";
            Log.Write($"answered: input {heardAt:0.00}s, setup {sentAt-heardAt:0.00}s, first phrase {phraseAt-sentAt:0.00}s, " +
                $"voice {first-phraseAt:0.00}s, {output} {first:0.00}s, all {clock.Elapsed.TotalSeconds:0.00}s, picture {seen.Jpeg?.Length / 1024 ?? 0} KB");
            Set(Mood.Quiet, stop); Answered?.Invoke();
            try { await b.WarmUp(persona, stop); }
            catch (Exception e) when (e is not OperationCanceledException) { Log.Error("preparing next conversation", e); }   // get the next conversation ready while the player plays
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (OperationCanceledException) { await Say("The AI took too long to answer. Try again.", stop); }
        catch (FriendlyException e) { Log.Error("answer", e); await Say(e.Message, stop); }
        catch (Exception e) { Log.Error("unexpected answer error", e); await Say("Sorry, I lost my train of thought. Try again.", stop); }
    }

    // Synthesize ahead of the player, with a bounded queue even for a long streamed answer.
    async IAsyncEnumerable<(string Text, float[] Samples, int Rate)> Prepare(
        IAsyncEnumerable<string> pieces, Action? firstPhrase,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken stop)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var token = lifetime.Token;
        var ready = Channel.CreateBounded<(string, float[], int)>(2);
        var work = Task.Run(async () =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                await foreach (var phrase in Sentences.Split(pieces, token))
                {
                    token.ThrowIfCancellationRequested();
                    firstPhrase?.Invoke();
                    firstPhrase = null;
                    var (samples, rate) = synthesize(phrase, token);
                    await ready.Writer.WriteAsync((phrase, samples, rate), token);
                }
                ready.Writer.Complete();
            }
            catch (Exception e) { ready.Writer.Complete(e); }
        });
        try
        {
            await foreach (var clip in ready.Reader.ReadAllAsync(stop)) yield return clip;
            await work;
        }
        finally { lifetime.Cancel(); }
    }

    (float[], int) Voice(string text, CancellationToken stop)
    {
        if (Pieces.Voice.Ready() is null) return ([], 0);
        try { return Speech.Say(text, Settings.Voice, Settings.Speed, stop); }
        catch (Exception e) when (e is not OperationCanceledException)
        { Log.Error("voice", e); return ([], 0); }
    }

    internal async Task<List<string>> Speak(IAsyncEnumerable<string> pieces, CancellationToken stop,
        Action? firstPhrase = null, Action<bool>? firstOutput = null)
    {
        var said = new List<string>();
        using var output = Speaker.Open();
        bool captions = false;
        await foreach (var (text, samples, rate) in Prepare(pieces, firstPhrase, stop))
        {
            stop.ThrowIfCancellationRequested();
            if (!captions)
            {
                try
                {
                    if (samples.Length > 0)
                        await output.Play(samples, rate, Settings.Volume, stop);
                    else
                    {
                        await output.Finish(stop);
                        captions = true;
                    }
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Log.Error("speaker", e);
                    output.Dispose();
                    captions = true;
                }
            }
            Set(Mood.Talking, stop, text, captions);
            if (said.Count == 0) firstOutput?.Invoke(!captions);
            said.Add(text);
            if (captions) await Task.Delay(ReadingTime(text), stop);
        }
        if (!captions && said.Count > 0)
        {
            try { await output.Finish(stop); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log.Error("finishing playback", e);
                Set(Mood.Talking, stop, said[^1], true);
                await Task.Delay(ReadingTime(said[^1]), stop);
            }
        }
        return said;
    }

    static TimeSpan ReadingTime(string text) => TimeSpan.FromSeconds(1.2 + text.Length * .045);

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
            await Speak(One(), stop);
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
    public Task WarmUp() => Task.WhenAll(
        Task.Run(() =>
        {
            try { if (Pieces.Voice.Ready() is not null) Speech.LoadVoice(Settings.Voice); }
            catch (Exception e) { Log.Error("voice warm-up", e); }
        }),
        Task.Run(() =>
        {
            try { if (Pieces.Ears.Ready() is not null) Speech.LoadEars(); }
            catch (Exception e) { Log.Error("recognition warm-up", e); }
        }),
        Task.Run(async () =>
        {
            try { if (Settings.Brain.Length > 0) await (await Brain(default)).WarmUp(Personalities.Persona(Settings), default); }
            catch (Exception e) { Log.Error("brain warm-up", e); }
        }));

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
