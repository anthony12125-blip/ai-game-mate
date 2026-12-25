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
                level = Speaker.Loudness(Math.Sqrt(sum / Math.Max(1, e.BytesRecorded / 2)));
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
}
