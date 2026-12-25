// AI Game Mate. Idea and design by AI Empanada. Code written 100% by Claude.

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
    public bool Busy { get; set; }                             // true while the settings window is testing the mic or learning a button
    public event Action? Changed; public event Action? Answered;

    readonly Lock gate = new(); CancellationTokenSource current = new(); DateTime pressed; Task<Look>? look; bool micOpen, isDown;
    IBrain? brain; string brainMadeFor = "";

    public Engine() { Button = new(Settings.ButtonCode); Button.Down += OnDown; Button.Up += OnUp; }

    void Set(Mood m, string? words = null) { Mood = m; if (words is not null) Words = words; Changed?.Invoke(); }

    CancellationToken Fresh() { lock (gate) { current.Cancel(); current = new(); return current.Token; } }

    void OnDown()
    {
        if (Busy) return;
        isDown = true; pressed = DateTime.UtcNow; var stop = Fresh(); Set(Mood.Quiet, "");
        look = Task.Run(() => ScreenGrabber.Take(Settings.SendPicture, OwnWindow));
        try { Mic.Open(Settings.Microphone); micOpen = true; } catch (FriendlyException e) { micOpen = false; Log.Write(e.Message); }
        _ = Task.Delay(TimeSpan.FromSeconds(HoldAfter), stop).ContinueWith(t => { if (t.IsCompletedSuccessfully && isDown && micOpen) Set(Mood.Listening); }, TaskScheduler.Default);
    }

    void OnUp()
    {
        if (!isDown) return;
        isDown = false; var held = (DateTime.UtcNow - pressed).TotalSeconds; var sound = Mic.Close(); var stop = Fresh(); var talked = held > HoldAfter && micOpen;
        Set(talked ? Mood.Thinking : Mood.Looking); var seen = look;
        _ = Task.Run(() => Answer(talked ? sound : [], seen!, stop), CancellationToken.None);
    }

    async Task Answer(float[] sound, Task<Look> seeing, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew(); double first = 0; var said = new List<string>();
        try
        {
            var asked = sound.Length > 0 && Pieces.Ears.Ready() is not null ? Speech.Hear(sound) : "";
            if (sound.Length > 0 && asked.Length == 0) Log.Write("held the button, but no words were heard"); var heardAt = clock.Elapsed.TotalSeconds;
            var seen = await seeing; Game = seen.Game; stop.ThrowIfCancellationRequested();
            if (seen.Black && asked.Length == 0) throw new FriendlyException("I only see a black screen. Set your game to borderless window in its video settings, and I will be able to see it.");
            var memory = new GameMemory(seen.Game); var persona = Personalities.Persona(Settings); var b = await Brain(stop);
            await foreach (var (text, samples, rate) in Prepare(Sentences.Split(b.Ask(new(persona, memory.Ask(asked, seen.Jpeg is not null), seen.Jpeg), stop), stop), stop))
            {
                if (first == 0) first = clock.Elapsed.TotalSeconds;
                said.Add(text); Set(Mood.Talking, text); await PlayOrShow(text, samples, rate, stop);
            }
            if (said.Count == 0) throw new FriendlyException("I got an empty answer. Try again, or pick another model.");
            memory.Learn(asked, string.Join(' ', said));
            LastTiming = $"Heard you in {heardAt:0.0} s, first word after {first:0.0} s."; Log.Write($"answered: hear {heardAt:0.0}s, first word {first:0.0}s, all {clock.Elapsed.TotalSeconds:0.0}s, picture {seen.Jpeg?.Length / 1024 ?? 0} KB");
            Set(Mood.Quiet, ""); Answered?.Invoke();
            await b.WarmUp(persona, CancellationToken.None);   // get the next conversation ready while the player plays
        }
        catch (OperationCanceledException) { }
        catch (FriendlyException e) { Log.Write("told the player: " + e.Message + (e.InnerException is { } i ? " <- " + i.Message : "")); await Say(e.Message, stop); }
        catch (Exception e) { Log.Write("unexpected: " + e); await Say("Sorry, I lost my train of thought. Try again.", stop); }
    }

    /// <summary>Makes the sound for the next sentence while the current one is still playing.</summary>
    async IAsyncEnumerable<(string, float[], int)> Prepare(IAsyncEnumerable<string> sentences, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken stop)
    {
        var ready = Channel.CreateBounded<(string, float[], int)>(2);
        var work = Task.Run(async () =>
        {
            try { await foreach (var s in sentences.WithCancellation(stop)) { var (a, r) = Voice(s); await ready.Writer.WriteAsync((s, a, r), stop); } ready.Writer.Complete(); }
            catch (Exception e) { ready.Writer.Complete(e); }
        }, CancellationToken.None);
        await foreach (var x in ready.Reader.ReadAllAsync(stop)) yield return x;
        await work;
    }

    (float[], int) Voice(string s)
    {
        if (Pieces.Voice.Ready() is null) return ([], 0);
        try { return Speech.Say(s, Settings.Voice, Settings.Speed); }
        catch (Exception e) { Log.Write("no voice: " + e.Message); return ([], 0); }      // the words still show up on screen
    }

    async Task PlayOrShow(string text, float[] samples, int rate, CancellationToken stop)
    {
        if (samples.Length > 0)
            try { await Speaker.Play(samples, rate, Settings.Volume, stop); return; }
            catch (FriendlyException e) { Log.Write(e.Message + " <- " + e.InnerException?.Message); }                  // no speakers: the words still show
        await Task.Delay(TimeSpan.FromSeconds(1.2 + text.Length * .045), stop);     // no voice yet: leave the words up long enough to read
    }

    /// <summary>Says something the app wrote itself, such as an explanation. Never uses the AI.</summary>
    public Task Tell(string text) => Say(text, Fresh());

    async Task Say(string text, CancellationToken stop)
    {
        try
        {
            async IAsyncEnumerable<string> One() { yield return text; await Task.CompletedTask; }
            await foreach (var (t, a, r) in Prepare(Sentences.Split(One(), stop), stop)) { Set(Mood.Talking, t); await PlayOrShow(t, a, r, stop); }
            Set(Mood.Quiet, "");
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Write("could not speak: " + e.Message); if (!stop.IsCancellationRequested) { Set(Mood.Talking, text); try { await Task.Delay(5000, stop); Set(Mood.Quiet, ""); } catch (OperationCanceledException) { } } }
    }

    public void Hush() { Fresh(); Set(Mood.Quiet, ""); }

    readonly SemaphoreSlim making = new(1, 1);
    /// <summary>The chosen AI. Made again whenever the choice, key or model changes.</summary>
    public async Task<IBrain> Brain(CancellationToken stop)
    {
        await making.WaitAsync(stop);
        try
        {
            var s = Settings; var now = string.Join('|', s.Brain, s.Model(s.Brain), s.LockedKeys.GetValueOrDefault(s.Brain, ""), s.CustomAddress, s.FastLane);
            if (brain is not null && now == brainMadeFor) return brain;
            if (brain is not null) await brain.DisposeAsync();
            brain = null; brain = BrainCatalog.Create(s); brainMadeFor = now; return brain;
        }
        finally { making.Release(); }
    }

    /// <summary>Loads the slow things in the background, so the first question is quick.</summary>
    public Task WarmUp() => Task.Run(async () =>
    {
        try { if (Pieces.Voice.Ready() is not null) Speech.LoadVoice(Settings.Voice); if (Pieces.Ears.Ready() is not null) Speech.LoadEars(); }
        catch (Exception e) { Log.Write("voice warm-up: " + e.Message); }
        try { if (Settings.Brain.Length > 0) await (await Brain(default)).WarmUp(Personalities.Persona(Settings), default); }
        catch (Exception e) { Log.Write("brain warm-up: " + e.Message); }
    });

    public async ValueTask DisposeAsync() { Button.Dispose(); Fresh(); Mic.Close(); if (brain is not null) await brain.DisposeAsync(); }
}
