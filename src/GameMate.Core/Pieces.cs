// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using ICSharpCode.SharpZipLib.BZip2;

namespace GameMate;

/// <summary>
/// The big files that are fetched once, on first use: the voice, the ears and (only for ChatGPT accounts) OpenAI's helper program.
/// Each one has a fixed version and a fingerprint, so a damaged or swapped file is thrown away instead of used.
/// </summary>
public sealed record Piece(string Name, string Url, long Bytes, string Sha256, string MainFile)
{
    string Folder => Path.Combine(Paths.Pieces, Sha256[..12]);
    string Done => Path.Combine(Folder, "ready");

    /// <summary>Path of the main file, or null if it still has to be fetched.</summary>
    public string? Ready() => File.Exists(Done) && File.Exists(Path.Combine(Folder, MainFile)) ? Path.Combine(Folder, MainFile) : null;

    public async Task<string> Fetch(IProgress<double>? progress, CancellationToken stop)
    {
        if (Ready() is { } have) return have;
        var file = Path.Combine(Paths.Temp, Sha256[..12] + ".download");
        try
        {
            using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            using var headers = CancellationTokenSource.CreateLinkedTokenSource(stop);
            headers.CancelAfter(TimeSpan.FromSeconds(45));
            using (var res = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, headers.Token))
            {
                res.EnsureSuccessStatusCode();
                await using var from = await res.Content.ReadAsStreamAsync(stop);
                await using var to = File.Create(file);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buf = new byte[1 << 17]; long got = 0;
                while (true)
                {
                    using var slow = CancellationTokenSource.CreateLinkedTokenSource(stop); slow.CancelAfter(TimeSpan.FromSeconds(45));
                    var n = await from.ReadAsync(buf, slow.Token);
                    if (n == 0) break;
                    hash.AppendData(buf, 0, n); await to.WriteAsync(buf.AsMemory(0, n), stop); got += n;
                    progress?.Report(Math.Min(0.95, 0.95 * got / Bytes));
                }
                if (!Convert.ToHexStringLower(hash.GetHashAndReset()).Equals(Sha256)) throw new FriendlyException($"The {Name} download was damaged. Try again.");
            }
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.CreateDirectory(Folder);
            await Task.Run(() => Unpack(file), stop);
            if (!File.Exists(Path.Combine(Folder, MainFile))) throw new FriendlyException($"The {Name} download was not what I expected.");
            await File.WriteAllTextAsync(Done, Url, stop);
            progress?.Report(1);
            return Path.Combine(Folder, MainFile);
        }
        catch (HttpRequestException e) { throw new FriendlyException($"I could not download the {Name}. Check your internet connection and try again.", e); }
        catch (OperationCanceledException e) when (!stop.IsCancellationRequested) { throw new FriendlyException($"The {Name} download stalled. Try again.", e); }
        catch (IOException e) { throw new FriendlyException($"I could not save the {Name}. Is the disk full?", e); }
        finally { try { File.Delete(file); } catch (IOException) { } }
    }

    void Unpack(string file)
    {
        if (Url.EndsWith(".zip")) { ZipFile.ExtractToDirectory(file, Folder, true); return; }
        using var raw = File.OpenRead(file);
        using var tar = new BZip2InputStream(raw);
        TarFile.ExtractToDirectory(tar, Folder, true);
    }
}

public static class Pieces
{
    const string Sherpa = "https://github.com/k2-fsa/sherpa-onnx/releases/download/";
    public static readonly Piece Voice = new("voices", Sherpa + "tts-models/kitten-micro-en-v0_8.tar.bz2", 44_423_643,
        "85faaea7511ca9d1d2f251fed0a4553bdf0d1ee046102fa60ddd8046c751f76f", Path.Combine("kitten-micro-en-v0_8", "model.onnx"));
    public static readonly Piece British = new("British voices", Sherpa + "tts-models/kokoro-int8-en-v0_19.tar.bz2", 103_248_205,
        "c9f0dd393615805b0bab050c340834d5e684e732aec91c0e860cd30e982c08bd", Path.Combine("kokoro-int8-en-v0_19", "model.int8.onnx"));
    public static readonly Piece Ears = new("ears", Sherpa + "asr-models/sherpa-onnx-moonshine-base-en-quantized-2026-02-27.tar.bz2", 111_266_225,
        "43232c1d13013d37317163baec3135bd771a186a4356f28c889bab453bb0e891", Path.Combine("sherpa-onnx-moonshine-base-en-quantized-2026-02-27", "encoder_model.ort"));
    public static readonly Piece Codex = new("ChatGPT helper", "https://github.com/openai/codex/releases/download/rust-v0.180.0/codex-app-server-x86_64-pc-windows-msvc.exe.zip", 102_000_000,
        "a2ec36b3639631678caed46f9e8f389ba7448499659b0a66ca0059e1e81d6092", "codex-app-server-x86_64-pc-windows-msvc.exe");
}
