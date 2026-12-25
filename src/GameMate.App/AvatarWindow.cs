// AI Game Mate. Idea and design by AI Empanada. Code written 100% by Claude.

using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace GameMate.App;

/// <summary>A see-through window that floats over the game. Clicks go through it unless the player is moving it.</summary>
sealed class AvatarWindow : Window
{
    readonly Engine engine; readonly AvatarView view = new(); readonly Stopwatch clock = Stopwatch.StartNew(); readonly DispatcherTimer top = new() { Interval = TimeSpan.FromSeconds(2) };
    double last; bool moving;

    public AvatarWindow(Engine e)
    {
        engine = e; Title = "AI Game Mate avatar"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false; Content = view; Fit(); Place();
        SourceInitialized += (_, _) => { Native.Ghost(this, true); engine.OwnWindow = new WindowInteropHelper(this).Handle; };
        MouseLeftButtonDown += (_, _) => { if (moving) DragMove(); };
        CompositionTarget.Rendering += Frame; top.Tick += (_, _) => { if (IsVisible) Native.KeepOnTop(this); }; top.Start();
        Closed += (_, _) => { CompositionTarget.Rendering -= Frame; top.Stop(); };
    }

    void Frame(object? sender, EventArgs e)
    {
        var now = clock.Elapsed.TotalSeconds; var quiet = engine.Mood == Mood.Quiet && !moving;
        if (now - last < (quiet ? 1 / 15.0 : 1 / 32.0)) return;                                   // calm when nothing happens, to leave the power for the game
        var dt = Math.Min(.1, now - last); last = now;
        var visible = engine.Settings.AlwaysFloating || !quiet; Opacity += ((visible ? 1 : 0) - Opacity) * .3; if (Opacity < .02 && !visible) { Opacity = 0; return; }
        view.Mood = engine.Mood; view.Words = engine.Settings.ShowWords || Pieces.Voice.Ready() is null ? engine.Words : ""; view.VoiceLevel = engine.Speaker.Level; view.MicLevel = engine.Mic.Level; view.Tick(dt);
    }

    /// <summary>Applies size, color and picture from the settings.</summary>
    public void Fit() { view.Use(engine.Settings); Width = Math.Max(340, engine.Settings.Size * 1.5); Height = engine.Settings.Size * 1.31 + 130; }

    public void Place()
    {
        var s = engine.Settings; var area = SystemParameters.WorkArea; double x = s.X, y = s.Y;
        var onScreen = !double.IsNaN(x) && !double.IsNaN(y) && x + 60 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && x + Width - 60 > SystemParameters.VirtualScreenLeft
            && y + 60 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight && y + 60 > SystemParameters.VirtualScreenTop;
        (Left, Top) = onScreen ? (x, y) : (area.Left + 10, area.Top + area.Height * .32);       // left side, above where most games keep their buttons
    }

    public bool Moving
    {
        get => moving;
        set { moving = value; view.Outline = value; Native.Ghost(this, !value); if (!value) { engine.Settings.X = Left; engine.Settings.Y = Top; engine.Settings.Save(); } }
    }
}
