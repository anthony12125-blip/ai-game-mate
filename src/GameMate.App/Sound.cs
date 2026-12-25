// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.IO;
using NAudio.Wave;

namespace GameMate.App;

/// <summary>The microphone. It is only open while the button is held (or during the mic test).</summary>
sealed class Mic
{
    readonly Lock gate = new(); WaveInEvent? input; MemoryStream? sound; volatile float level;
    public float Level => level;

    public static IReadOnlyList<(int Id, string Name)> All() =>
        [(-1, "Windows default"), .. Enumerable.Range(0, WaveInEvent.DeviceCount).Select(i => (i, WaveInEvent.GetCapabilities(i).ProductName))];

    public void Open(int device)
    {
        lock (gate)
        {
            Shut(); if (WaveInEvent.DeviceCount == 0) throw new FriendlyException("I can't find a microphone. You can still tap the button, and I will look at the screen.");
            if (device >= WaveInEvent.DeviceCount) device = -1;
            var to = new MemoryStream(); var w = new WaveInEvent { DeviceNumber = device, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 30 };
            w.DataAvailable += (_, e) =>
            {
                if (to.Length < 16000 * 2 * 60) lock (to) to.Write(e.Buffer, 0, e.BytesRecorded);      // one minute is plenty
                double sum = 0; for (var i = 0; i + 1 < e.BytesRecorded; i += 2) { var s = BitConverter.ToInt16(e.Buffer, i) / 32768.0; sum += s * s; }
                level = Loudness(Math.Sqrt(sum / Math.Max(1, e.BytesRecorded / 2)));
            };
            try { w.StartRecording(); }
            catch (NAudio.MmException e) { w.Dispose(); throw new FriendlyException("Windows would not let me use the microphone. Check Settings, Privacy, Microphone.", e); }
            (input, sound) = (w, to);
        }
    }

    public float[] Close()
    {
        lock (gate)
        {
            var from = sound; Shut(); if (from is null) return [];
            byte[] b; lock (from) b = from.ToArray();
            var f = new float[b.Length / 2]; for (var i = 0; i < f.Length; i++) f[i] = BitConverter.ToInt16(b, i * 2) / 32768f;
            return f;
        }
    }

    void Shut() { var w = input; input = null; sound = null; level = 0; if (w is null) return; try { w.StopRecording(); } catch (NAudio.MmException) { } w.Dispose(); }

    /// <summary>0 for quiet, 1 for loud, on a scale that matches how loud things seem.</summary>
    public static float Loudness(double rms) => (float)Math.Clamp((20 * Math.Log10(rms + 1e-6) + 50) / 38, 0, 1);
}

/// <summary>Plays one sentence at a time and says how loud it is right now, which moves the mouth.</summary>
sealed class Speaker
{
    volatile WaveOutEvent? playing; float[] shape = []; const double Step = .03;

    public float Level
    {
        get
        {
            var p = playing; if (p is null) return 0;
            try { var i = (int)(p.GetPosition() / (double)p.OutputWaveFormat.AverageBytesPerSecond / Step); var s = shape; return i >= 0 && i < s.Length ? s[i] : 0; }
            catch (Exception e) when (e is NAudio.MmException or NullReferenceException or ObjectDisposedException) { return 0; }
        }
    }

    public async Task Play(float[] samples, int rate, double volume, CancellationToken stop)
    {
        if (samples.Length == 0) return;
        var n = Math.Max(1, (int)(rate * Step)); var env = new float[samples.Length / n + 1];
        for (var i = 0; i < env.Length; i++) { double sum = 0; var c = 0; for (var j = i * n; j < Math.Min(samples.Length, (i + 1) * n); j++, c++) sum += samples[j] * samples[j]; env[i] = c == 0 ? 0 : Mic.Loudness(Math.Sqrt(sum / c)); }
        var pcm = new byte[samples.Length * 2]; for (var i = 0; i < samples.Length; i++) BitConverter.TryWriteBytes(pcm.AsSpan(i * 2), (short)(Math.Clamp(samples[i] * volume, -1, 1) * 32767));
        using var src = new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(rate, 16, 1)); using var o = new WaveOutEvent { DesiredLatency = 120 };
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); o.PlaybackStopped += (_, e) =>
        {
            if (e.Exception is { } error) done.TrySetException(error);
            else done.TrySetResult();
        };
        try { o.Init(src); shape = env; playing = o; o.Play(); }
        catch (NAudio.MmException e) { playing = null; throw new FriendlyException("I can't play sound. Check your speakers or headphones.", e); }
        try { await done.Task.WaitAsync(TimeSpan.FromSeconds(samples.Length / (double)rate + 5), stop); }
        finally { playing = null; try { o.Stop(); } catch (NAudio.MmException) { } }
    }
}
