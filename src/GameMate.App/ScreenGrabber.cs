// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace GameMate.App;

sealed record Look(string Game, byte[]? Jpeg, bool Black);

/// <summary>Takes one picture of the screen the game is on. The picture stays in memory and is never kept.</summary>
static class ScreenGrabber
{
    static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "firefox", "opera", "brave", "vivaldi" };

    public static Look Take(bool picture, nint own)
    {
        var w = Native.GetForegroundWindow(); var game = Game(w);
        if (!picture) return new(game, null, false);
        try
        {
            var area = System.Windows.Forms.Screen.FromHandle(w).Bounds;
            Native.HideFromPictures(own, true);
            using var full = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb);
            try { Thread.Sleep(25); using var g = Graphics.FromImage(full); g.CopyFromScreen(area.Location, Point.Empty, area.Size); }
            finally { Native.HideFromPictures(own, false); }
            var k = Math.Min(1, 1440.0 / Math.Max(area.Width, area.Height));
            using var small = new Bitmap((int)(area.Width * k), (int)(area.Height * k), PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(full, 0, 0, small.Width, small.Height); }
            if (IsBlack(small)) return new(game, null, true);
            using var ms = new MemoryStream(); using var q = new EncoderParameters(1); q.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 80L);
            small.Save(ms, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), q);
            return new(game, ms.ToArray(), false);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException or System.Runtime.InteropServices.ExternalException) { Log.Error("picture failed", e); return new(game, null, true); }
    }

    /// <summary>True when the picture is empty, which happens with "exclusive fullscreen" games.</summary>
    static bool IsBlack(Bitmap b)
    {
        for (var y = 1; y < 24; y++) for (var x = 1; x < 40; x++) { var c = b.GetPixel(b.Width * x / 40, b.Height * y / 24); if (c.R + c.G + c.B > 24) return false; }
        return true;
    }

    internal static string Name(uint id, string process)
    {
        var file = Native.ProgramFile(id); if (file.Length == 0) return GameName.Pick("", null, null, process);
        try { var v = FileVersionInfo.GetVersionInfo(file); return GameName.Pick(file, v.ProductName, v.FileDescription, process); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return GameName.Pick(file, null, null, process); }
    }

    static string Game(nint w)
    {
        try
        {
            Native.GetWindowThreadProcessId(w, out var id); if (id == 0) return "Unknown game";
            using var p = Process.GetProcessById((int)id);
            if (id == Environment.ProcessId) return "Trying things out";
            if (Browsers.Contains(p.ProcessName)) return "Web browser";
            if (p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return "Windows desktop";
            // Window captions can contain document names, chat previews or other private text.
            return Name(id, p.ProcessName);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return "Unknown game"; }
    }
}
