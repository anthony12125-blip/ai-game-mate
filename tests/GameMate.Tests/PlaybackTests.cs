using GameMate;
using GameMate.App;
using NAudio.Wave;
using System.Threading.Channels;
using Xunit;

public sealed class PlaybackTests
{
    static async IAsyncEnumerable<string> Feed(string text, int size)
    {
        for (int i = 0; i < text.Length; i += size)
        {
            yield return text[i..Math.Min(text.Length, i + size)];
            await Task.Yield();
        }
    }

    [Theory, InlineData(1), InlineData(3), InlineData(500)]
    public async Task Opening_is_short_and_the_rest_is_spoken_once(int size)
    {
        const string text = "Take the next turn, then speak to Dr. Smith at 3.5 miles and collect 1,000 coins. Good luck!";
        var parts = new List<string>();
        await foreach (var part in Sentences.Split(Feed(text, size))) parts.Add(part);
        Assert.Equal("Take the next turn,", parts[0]);
        Assert.Equal(text, string.Join(' ', parts));
        Assert.Contains(parts, p => p.Contains("Dr. Smith") && p.Contains("3.5"));
        Assert.Contains(parts, p => p.Contains("1,000"));
    }

    [Fact]
    public async Task No_punctuation_still_bounds_the_first_inference()
    {
        var input = Channel.CreateUnbounded<string>();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var parts = Sentences.Split(input.Reader.ReadAllAsync(), stop.Token).GetAsyncEnumerator();
        input.Writer.TryWrite("The exit is straight ahead beyond the tall");
        Assert.True(await parts.MoveNextAsync());
        Assert.Equal("The exit is straight ahead", parts.Current);
        input.Writer.TryWrite(" tree");
        input.Writer.Complete();
        Assert.True(await parts.MoveNextAsync());
        Assert.Equal("beyond the tall tree", parts.Current);
        Assert.False(await parts.MoveNextAsync());
    }

    [Fact]
    public void Output_keeps_order_across_buffers_and_starvation_then_drains()
    {
        var stream = new ReplyPcm();
        byte[] b = new byte[4];
        var first = stream.Queue([1, 0, -.5f], 1);
        var second = stream.Queue([.5f], 2);
        Assert.False(first.IsCompleted);
        Assert.Equal(4, stream.Read(b, out var level));
        Assert.True(level > 0);
        Assert.True(first.IsCompletedSuccessfully);
        Assert.False(second.IsCompleted);
        Assert.Equal(32767, BitConverter.ToInt16(b));
        Assert.Equal(0, BitConverter.ToInt16(b, 2));
        Assert.Equal(4, stream.Read(b, out _));
        Assert.True(second.IsCompletedSuccessfully);
        Assert.Equal(-16383, BitConverter.ToInt16(b));
        Assert.Equal(32767, BitConverter.ToInt16(b, 2));
        Assert.Equal(4, stream.Read(b, out var quiet));
        Assert.Equal(0, quiet);
        Assert.All(b, x => Assert.Equal(0, x));
        var last = stream.Queue([-1], 1);
        stream.Complete();
        Assert.Equal(2, stream.Read(b, out _));
        Assert.True(last.IsCompletedSuccessfully);
        Assert.Equal(-32767, BitConverter.ToInt16(b));
        Assert.Equal(0, stream.Read(b, out _));
        Assert.Throws<InvalidOperationException>(() => { _ = stream.Queue([1], 1); });
    }

    // Pull the real provider manually, so the test controls exactly when the driver needs audio.
    sealed class Device : IWavePlayer
    {
        public readonly TaskCompletionSource Opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IWaveProvider Source { get; private set; } = null!;
        public int Plays;
        public bool Disposed;
        public void Init(IWaveProvider source) => Source = source;
        public WaveFormat OutputWaveFormat => Source.WaveFormat;
        public PlaybackState PlaybackState { get; private set; }
        public float Volume { get; set; }
        public event EventHandler<StoppedEventArgs>? PlaybackStopped;
        public void Play() { Plays++; PlaybackState = PlaybackState.Playing; Opened.TrySetResult(); }
        public void Stop() { PlaybackState = PlaybackState.Stopped; PlaybackStopped?.Invoke(this, new StoppedEventArgs()); }
        public void Pause() => PlaybackState = PlaybackState.Paused;
        public void Dispose() => Disposed = true;
        public short Pull()
        {
            byte[] b = new byte[2];
            if (Source.Read(b, 0, 2) == 0) Stop();
            return BitConverter.ToInt16(b);
        }
    }

    [Theory, InlineData("Go left."), InlineData("Go left. "), InlineData("Take the next turn, ")]
    public async Task Actual_player_starts_before_the_next_token_and_reuses_one_device(string first)
    {
        var device = new Device();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var engine = new Engine((text, _) => (text == first.Trim() ? [1f, .5f] : [-1f], 24000), new Speaker(() => device));
        var input = Channel.CreateUnbounded<string>();
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = engine.Speak(input.Reader.ReadAllAsync(), stop.Token, firstOutput: audio => started.TrySetResult(audio));
        input.Writer.TryWrite(first);
        await device.Opened.Task.WaitAsync(stop.Token);
        Assert.False(started.Task.IsCompleted);
        Assert.Equal(32767, device.Pull());
        Assert.True(await started.Task.WaitAsync(stop.Token));
        Assert.Equal(first.Trim(), engine.Words);
        Assert.True(engine.Speaker.Level > 0);
        Assert.False(answer.IsCompleted);
        input.Writer.TryWrite("Then go right.");
        input.Writer.Complete();
        Assert.Equal(16383, device.Pull());
        var samples = new List<short>();
        while (device.PlaybackState != PlaybackState.Stopped)
        {
            var sample = device.Pull();
            if (sample != 0) samples.Add(sample);
            await Task.Delay(1, stop.Token);
        }
        Assert.Equal(new short[] { -32767 }, samples);
        Assert.Equal(new[] { first.Trim(), "Then go right." }, await answer);
        Assert.Equal(1, device.Plays);
        Assert.True(device.Disposed);
        Assert.Equal(0, engine.Speaker.Level);
    }

    [Fact]
    public async Task Interruption_does_not_wait_for_the_driver_or_the_AI()
    {
        var device = new Device();
        await using var engine = new Engine((_, _) => ([.3f, .5f], 24000), new Speaker(() => device));
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var input = Channel.CreateUnbounded<string>();
        input.Writer.TryWrite("Almost there.");
        var reply = engine.Speak(input.Reader.ReadAllAsync(), stop.Token);
        await device.Opened.Task.WaitAsync(stop.Token);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reply.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.True(device.Disposed);
        Assert.Equal(PlaybackState.Stopped, device.PlaybackState);
        Assert.Equal(0, engine.Speaker.Level);
    }
}
