// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.IO;
using NAudio.Wave;

namespace GameMate.App;

/// <summary>Keep the output device open between phrases of a reply.</summary>
sealed class Speaker
{
    readonly Func<IWavePlayer> create;
    public Speaker(Func<IWavePlayer>? create = null)
        => this.create = create ?? (() => new WaveOutEvent { DesiredLatency = 60, NumberOfBuffers = 2 });

    /// <summary>0 for quiet, 1 for loud, on a scale that matches how loud things seem.</summary>
    public static float Loudness(double rms) => (float)Math.Clamp((20 * Math.Log10(rms + 1e-6) + 50) / 38, 0, 1);

    Session? active;
    public float Level => Volatile.Read(ref active)?.Level ?? 0;
    public Session Open() => new(this);

    internal sealed class Session(Speaker owner) : IWaveProvider, IDisposable
    {
        readonly ReplyPcm pcm = new();
        readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IWavePlayer? output;
        TimeSpan timeout = TimeSpan.FromSeconds(5);
        public WaveFormat WaveFormat { get; private set; } = null!;
        public volatile float Level;

        public int Read(byte[] buffer, int offset, int count)
        {
            int n = pcm.Read(buffer.AsSpan(offset, count), out var rms);
            Level = Loudness(rms);
            return n;
        }

        // Return when the driver pulls the first samples, not at the end of the clip.
        public async Task Play(float[] samples, int rate, double volume, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            if (output is not null && rate != WaveFormat.SampleRate)
                throw new InvalidOperationException("Audio format changed during an answer.");
            var started = pcm.Queue(samples, volume);
            if (output is null)
            {
                WaveFormat = new WaveFormat(rate, 16, 1);
                output = owner.create();
                output.PlaybackStopped += (_, e) =>
                {
                    if (e.Exception is { } error) stopped.TrySetException(error);
                    else stopped.TrySetResult();
                };
                output.Init(this);
                stop.ThrowIfCancellationRequested();
                Volatile.Write(ref owner.active, this);
                output.Play();
            }

            var next = await Task.WhenAny(started, stopped.Task).WaitAsync(timeout, stop);
            if (next == stopped.Task)
            {
                await stopped.Task;
                throw new IOException("The output device stopped.");
            }
            timeout = TimeSpan.FromSeconds(samples.Length / (double)rate + 5);
        }

        public async Task Finish(CancellationToken stop)
        {
            if (output is null) return;
            pcm.Complete();
            await stopped.Task.WaitAsync(timeout, stop);
        }

        public void Dispose()
        {
            Interlocked.CompareExchange(ref owner.active, null, this);
            if (output is null) return;
            pcm.Complete();
            try { output.Stop(); } catch (NAudio.MmException) { }
            try { output.Dispose(); } catch (NAudio.MmException) { }
            output = null;
        }
    }
}
