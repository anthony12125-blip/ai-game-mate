// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

namespace GameMate.App;

/// <summary>One PCM stream per answer. The audio thread never waits for the model.</summary>
sealed class ReplyPcm
{
    readonly Lock gate = new();
    readonly Queue<(float[] Samples, double Volume, TaskCompletionSource Started)> clips = new();
    int offset;
    bool finished;

    // The producer waits for this clip to reach the output before queuing another one.
    // That leaves at most the playing clip and one look-ahead clip in this queue.
    public Task Queue(float[] samples, double volume)
    {
        ArgumentOutOfRangeException.ThrowIfZero(samples.Length);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (finished) throw new InvalidOperationException("The reply has ended.");
            clips.Enqueue((samples, volume, started));
        }
        return started.Task;
    }

    public void Complete() { lock (gate) finished = true; }

    public int Read(Span<byte> buffer, out double rms)
    {
        int written = 0;
        double power = 0;
        lock (gate)
        {
            while (written + 1 < buffer.Length && clips.TryPeek(out var clip))
            {
                int count = Math.Min((buffer.Length - written) / 2, clip.Samples.Length - offset);
                for (var i = 0; i < count; i++)
                {
                    float sample = clip.Samples[offset + i];
                    power += sample * sample;
                    var pcm = (short)(Math.Clamp(sample * clip.Volume, -1, 1) * 32767);
                    BitConverter.TryWriteBytes(buffer[written..], pcm);
                    written += 2;
                }
                if (offset == 0) clip.Started.TrySetResult();
                offset += count;
                if (offset == clip.Samples.Length) { clips.Dequeue(); offset = 0; }
            }
            rms = Math.Sqrt(power / Math.Max(1, written / 2));
            if (finished) return written;
            // A pause in the provider or synthesizer isn't end of stream.
            buffer[written..].Clear();
            return buffer.Length;
        }
    }
}
