// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameMate.App;

/// <summary>
/// The floating mate, drawn by code: a glowing orb with a face. If the player adds their own picture, that is shown instead.
/// Under it sits a small pill: sound bars while you hold the button, an eye when you tapped, dots while it thinks.
/// </summary>
sealed class AvatarView : FrameworkElement
{
    readonly float[] bars = new float[32]; double time, blinkAt = 2, level, show; readonly Random random = new(7);
    BitmapSource? picture, talking; string pictureFrom = "", talkingFrom = ""; Color color = Colors.Orange; string colorFrom = "";
    public Mood Mood { get; set; } public double VoiceLevel { get; set; } public double MicLevel { get; set; } public string Words { get; set; } = "";
    public double Size { get; set; } = 220; public bool Outline { get; set; }

    public void Use(Settings s)
    {
        Size = s.Size;
        if (colorFrom != s.Color) { colorFrom = s.Color; try { color = (Color)ColorConverter.ConvertFromString(s.Color); } catch (FormatException) { color = Color.FromRgb(255, 122, 26); } }
        if (pictureFrom != s.Picture) { pictureFrom = s.Picture; picture = Load(s.Picture); }
        if (talkingFrom != s.TalkingPicture) { talkingFrom = s.TalkingPicture; talking = Load(s.TalkingPicture); }
    }

    public static BitmapSource? Load(string file)
    {
        if (file.Length == 0 || !File.Exists(file)) return null;
        try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; b.DecodePixelWidth = 640; b.UriSource = new Uri(file); b.EndInit(); b.Freeze(); return b; }
        catch (Exception e) when (e is NotSupportedException or IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException) { Log.Error("picture could not be opened", e); return null; }
    }

    public void Tick(double dt)
    {
        time += dt; var want = Mood == Mood.Talking ? VoiceLevel : 0; level += (want - level) * (want > level ? .7 : .35);
        show += ((Mood is Mood.Listening or Mood.Looking or Mood.Thinking ? 1 : 0) - show) * .3;
        Array.Copy(bars, 1, bars, 0, bars.Length - 1); bars[^1] = Mood == Mood.Listening ? (float)(MicLevel * MicLevel) : 0;
        if (time > blinkAt + .14) blinkAt = time + 2 + random.NextDouble() * 3.5;
        InvalidateVisual();
    }

    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    static SolidColorBrush Fill(Color c, double a = 1) { var b = new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(a, 0, 1) * 255), c.R, c.G, c.B)); b.Freeze(); return b; }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, r = Size / 2, bob = Math.Sin(time * 1.7) * r * .03; var c = new Point(w / 2, r * 1.22 + bob);
        if (Outline) d.DrawRoundedRectangle(Fill(Colors.Black, .35), new Pen(Fill(color), 3) { DashStyle = DashStyles.Dash }, new Rect(2, 2, w - 4, ActualHeight - 4), 18, 18);
        if (picture is not null) DrawPicture(d, c, r); else DrawOrb(d, c, r * .72);
        if (show > .05) DrawPill(d, new Point(w / 2, r * 2.32), r);
        if (Words.Length > 0) DrawWords(d, w, r * 2.62);
    }

    void DrawPicture(DrawingContext d, Point c, double r)
    {
        var p = talking is not null && level > .3 ? talking : picture!; var k = Math.Min(2 * r / p.PixelWidth, 2 * r / p.PixelHeight) * (1 + level * .06);
        Glow(d, c, r * 1.05, level * .6);
        d.DrawImage(p, new Rect(c.X - p.PixelWidth * k / 2, c.Y - p.PixelHeight * k / 2 - level * r * .05, p.PixelWidth * k, p.PixelHeight * k));
    }

    void Glow(DrawingContext d, Point c, double r, double strength)
    {
        var g = new RadialGradientBrush { GradientStops = { new(Color.FromArgb((byte)(200 * Math.Clamp(strength, 0, 1)), color.R, color.G, color.B), .55), new(Color.FromArgb(0, color.R, color.G, color.B), 1) } };
        d.DrawEllipse(g, null, c, r * 1.35, r * 1.35);
    }

    void DrawOrb(DrawingContext d, Point c, double r)
    {
        Glow(d, c, r, .45 + level * .5); r *= 1 + level * .035;
        // ears of light on both sides, like a headset
        for (var side = -1; side <= 1; side += 2) d.DrawRoundedRectangle(Fill(Mix(color, Colors.Black, .45)), null, new Rect(c.X + side * r * 1.0 - r * .13, c.Y - r * .3, r * .26, r * .6), r * .13, r * .13);
        var body = new RadialGradientBrush { GradientOrigin = new(.35, .22), Center = new(.45, .4), RadiusX = .75, RadiusY = .75, GradientStops = { new(Mix(color, Colors.White, .62), 0), new(color, .42), new(Mix(color, Colors.Black, .62), 1) } };
        d.DrawEllipse(body, null, c, r, r);
        d.DrawEllipse(Fill(Colors.White, .28), null, new Point(c.X - r * .36, c.Y - r * .62), r * .26, r * .11);
        // the visor
        var visor = new Rect(c.X - r * .74, c.Y - r * .36, r * 1.48, r * .92); d.DrawRoundedRectangle(Fill(Color.FromRgb(20, 16, 14)), new Pen(Fill(Mix(color, Colors.White, .35), .7), r * .025), visor, r * .4, r * .4);
        var light = Fill(Mix(color, Colors.White, .72)); double ex = 0, ey = 0, tall = 1;
        if (Mood == Mood.Looking) { ex = Math.Sin(time * 5) * r * .15; tall = 1.25; }
        if (Mood == Mood.Thinking) { ex = r * .08; ey = -r * .08 + Math.Sin(time * 3) * r * .02; tall = .8; }
        if (Mood == Mood.Listening) tall = 1.15 + MicLevel * .25;
        if (Mood is Mood.Quiet or Mood.Talking && time > blinkAt) tall = .1;
        for (var side = -1; side <= 1; side += 2) { var h = r * .3 * tall; d.DrawRoundedRectangle(light, null, new Rect(c.X + side * r * .31 - r * .085 + ex, c.Y - r * .06 - h / 2 + ey, r * .17, h), r * .085, Math.Min(r * .085, h / 2)); }
        // the mouth: a smile when quiet, sound bars when talking
        var my = c.Y + r * .33;
        if (Mood == Mood.Talking) for (var i = -3; i <= 3; i++) { var h = r * (.05 + .26 * level * (.55 + .45 * Math.Abs(Math.Sin(time * 13 + i * 1.7))) * (1 - Math.Abs(i) * .17)); d.DrawRoundedRectangle(light, null, new Rect(c.X + i * r * .092 - r * .027, my - h / 2, r * .054, h), r * .027, r * .027); }
        else
        {
            var wide = Mood == Mood.Thinking ? .09 : .19; var g = new StreamGeometry();
            using (var s = g.Open()) { s.BeginFigure(new Point(c.X - r * wide, my - r * .03), false, false); s.QuadraticBezierTo(new Point(c.X, my + r * (Mood == Mood.Thinking ? -.03 : .12)), new Point(c.X + r * wide, my - r * .03), true, true); }
            g.Freeze(); d.DrawGeometry(null, new Pen(light, r * .055) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
        }
    }

    void DrawPill(DrawingContext d, Point c, double r)
    {
        double h = Math.Max(26, r * .34), w = Mood == Mood.Listening ? h * 5.2 : Mood == Mood.Looking ? h * 1.7 : h * 2.1; d.PushOpacity(show);
        d.DrawRoundedRectangle(Fill(Color.FromRgb(13, 12, 11), .82), null, new Rect(c.X - w / 2, c.Y - h / 2, w, h), h / 2, h / 2);
        if (Mood == Mood.Listening) { var step = (w - h) / bars.Length; for (var i = 0; i < bars.Length; i++) { var b = Math.Max(h * .1, bars[i] * h * .74); d.DrawRoundedRectangle(Fill(Colors.White, .95), null, new Rect(c.X - w / 2 + h / 2 + i * step, c.Y - b / 2, step * .6, b), step * .3, step * .3); } }
        else if (Mood == Mood.Looking)
        {
            var glow = Fill(Mix(color, Colors.White, .35), .7 + .3 * Math.Sin(time * 5)); var g = new StreamGeometry(); double x = h * .5, y = h * .36;
            using (var s = g.Open()) { s.BeginFigure(new Point(c.X - x, c.Y), true, true); s.QuadraticBezierTo(new Point(c.X, c.Y - y * 1.7), new Point(c.X + x, c.Y), true, true); s.QuadraticBezierTo(new Point(c.X, c.Y + y * 1.7), new Point(c.X - x, c.Y), true, true); }
            g.Freeze(); d.DrawGeometry(glow, null, g); d.DrawEllipse(Fill(Color.FromRgb(13, 12, 11)), null, c, h * .17, h * .17); d.DrawEllipse(glow, null, c, h * .07, h * .07);
        }
        else for (var i = 0; i < 3; i++) d.DrawEllipse(Fill(Colors.White, .55 + .4 * Math.Sin(time * 6 - i * .9)), null, new Point(c.X + (i - 1) * h * .45, c.Y), h * .13, h * .13);
        d.Pop();
    }

    void DrawWords(DrawingContext d, double w, double y)
    {
        var t = new FormattedText(Words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Math.Clamp(Size * .075, 14, 22), Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        { MaxTextWidth = w - 36, MaxTextHeight = Math.Max(20, ActualHeight - y - 18), TextAlignment = TextAlignment.Center, Trimming = TextTrimming.WordEllipsis };
        d.DrawRoundedRectangle(Fill(Color.FromRgb(13, 12, 11), .82), null, new Rect((w - t.WidthIncludingTrailingWhitespace) / 2 - 14, y, t.WidthIncludingTrailingWhitespace + 28, t.Height + 14), 14, 14);
        d.DrawText(t, new Point(18, y + 7));
    }
}
