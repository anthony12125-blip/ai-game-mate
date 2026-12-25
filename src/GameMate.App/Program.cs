// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace GameMate.App;

/// <summary>AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).</summary>
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var test = Array.IndexOf(args, "--selftest");
        if (test >= 0 && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AIGAMEMATE_HOME")))
            Environment.SetEnvironmentVariable("AIGAMEMATE_HOME", Path.Combine(Path.GetTempPath(), "game-mate-selftest-" + Guid.NewGuid().ToString("N")));
        using var one = new Mutex(true, @"Local\AIGameMate", out var first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AIGameMateShow");
        if (!first && test < 0) { show.Set(); return 0; }                    // already running: bring that window up instead

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown, ThemeMode = ThemeMode.Dark };
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Error("window problem", e.Exception); if (test >= 0) return;
            e.Handled = true; MessageBox.Show("Something went wrong, but I am still running.\n\n" + e.Exception.Message, Credits.App);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("crash: " + e.ExceptionObject.GetType().Name);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("background", e.Exception); e.SetObserved(); };

        var engine = new Engine(); var avatar = new AvatarWindow(engine); var main = new MainWindow(engine, avatar); var code = 0;
        avatar.Show();
        if (test >= 0) app.Dispatcher.InvokeAsync(async () => { code = await SelfTest.Run(engine, avatar, main, args.Length > test + 1 ? args[test + 1] : "selftest"); app.Shutdown(); }, DispatcherPriority.ApplicationIdle);

        using var icon = LoadIcon(); using var tray = new Forms.NotifyIcon { Icon = icon, Text = Credits.App, Visible = true, ContextMenuStrip = new() };
        void Open() { main.Show(); if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.Activate(); }
        tray.ContextMenuStrip.Items.Add("Open", null, (_, _) => Open()); tray.ContextMenuStrip.Items.Add("Be quiet", null, (_, _) => engine.Hush());
        tray.ContextMenuStrip.Items.Add("Quit", null, (_, _) => app.Shutdown()); tray.DoubleClick += (_, _) => Open();
        main.Hidden += () => { if (!engine.Settings.Welcomed) return; tray.ShowBalloonTip(4000, Credits.App, "I am still here. Double-click my icon to open me, or right-click it to quit.", Forms.ToolTipIcon.None); };
        var watch = new Thread(() => { while (true) { show.WaitOne(); app.Dispatcher.InvokeAsync(Open); } }) { IsBackground = true }; if (test < 0) watch.Start();

        if (test < 0) { Open(); _ = main.Begin(); }
        app.Run(); tray.Visible = false;
        Task.Run(async () => await engine.DisposeAsync()).Wait(TimeSpan.FromSeconds(5));
        return code;
    }

    static System.Drawing.Icon LoadIcon() { using var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/icon.ico")).Stream; return new System.Drawing.Icon(s, 32, 32); }

    public static void OpenLink(string what)
    {
        try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException) { Log.Error("could not open", e); MessageBox.Show("Windows could not open this:\n\n" + what, Credits.App); }
    }
}

/// <summary>Checks the real program on a real Windows PC without a person: every page, every face, the screen picture and the voice. Used by the automatic build.</summary>
static class SelfTest
{
    public static async Task<int> Run(Engine engine, AvatarWindow avatar, MainWindow main, string folder)
    {
        var bad = 0; Directory.CreateDirectory(folder); var report = new List<string>();
        void Say(bool ok, string what) { if (!ok) bad++; report.Add((ok ? "PASS  " : "FAIL  ") + what); }
        async Task Try(string what, Func<Task<bool>> f) { try { Say(await f(), what); } catch (Exception e) { Say(false, what + ": " + e); } }

        await Try("avatar window is up", async () => { await Task.Delay(1500); return avatar.IsVisible && engine.OwnWindow != 0; });
        main.Show();
        foreach (var page in main.Pages)
            await Try("page " + page, async () => { main.Go(page); await Task.Delay(400); Save((FrameworkElement)main.Content, Path.Combine(folder, "page-" + page.Replace(' ', '-').ToLowerInvariant() + ".png"), 1); return true; });
        foreach (var mood in Enum.GetValues<Mood>())
            await Try("face " + mood, async () =>
            {
                var v = new AvatarView { Width = 340, Height = 420, Mood = mood, Words = mood == Mood.Talking ? "Pull your spears back, their cavalry is coming." : "" }; v.Use(engine.Settings);
                v.Measure(new(340, 420)); v.Arrange(new(0, 0, 340, 420));
                for (var i = 0; i < 40; i++) { v.MicLevel = v.VoiceLevel = .45 + .45 * Math.Sin(i * .8); v.Tick(.03); }
                v.UpdateLayout(); await Task.Yield(); Save(v, Path.Combine(folder, "face-" + mood.ToString().ToLowerInvariant() + ".png"), 1); return true;
            });
        await Try("picture of the screen", async () => { var l = await Task.Run(() => ScreenGrabber.Take(true, engine.OwnWindow)); if (l.Jpeg is not null) File.WriteAllBytes(Path.Combine(folder, "screen.jpg"), l.Jpeg); report.Add($"      game: {l.Game}, black: {l.Black}"); return l.Jpeg is not null; });
        await Try("the game's name comes from its program file", () =>
        {
            var name = ScreenGrabber.Name((uint)Environment.ProcessId, "wrong"); report.Add("      " + name); return Task.FromResult(name == Credits.App);
        });
        await Try("a key is encrypted and comes back", () => { var s = new Settings(); s.SetKey("x", "abc"); return Task.FromResult(s.Key("x") == "abc" && Convert.FromBase64String(s.LockedKeys["x"]).Length > 20); });
        await Try("button has a name", () => { report.Add("      " + Native.KeyName(0x77) + ", " + Native.KeyName(0x4D)); return Task.FromResult(Native.KeyName(0x77) == "F8"); });
        await Try("voice and ears", async () =>
        {
            await Pieces.Voice.Fetch(null, default); await Pieces.Ears.Fetch(null, default); return await Task.Run(() =>
            {
                engine.Speech.LoadVoice("jasper"); engine.Speech.LoadEars(); var w = Stopwatch.StartNew(); var (a, rate) = engine.Speech.Say("Where should I put my archers?", "jasper", 1); var t = w.Elapsed.TotalSeconds;
                var low = new float[(int)((long)a.Length * 16000 / rate)]; for (var i = 0; i < low.Length; i++) low[i] = a[(int)((long)i * rate / 16000)];
                var heard = engine.Speech.Hear(low); report.Add($"      made {(double)a.Length / rate:0.0}s of speech in {t:0.00}s, heard back: {heard}"); return heard.Contains("should I put", StringComparison.OrdinalIgnoreCase);
            });
        });
        await Try("ChatGPT helper starts and offers a sign-in page", async () =>
        {
            await Pieces.Codex.Fetch(null, default); await using var b = new CodexBrain("", false); if (await b.Account(default) is not null) return true;
            using var stop = new CancellationTokenSource(); var page = "";
            try { await b.SignIn(u => { page = u; stop.Cancel(); }, stop.Token); } catch (OperationCanceledException) { }
            return page.StartsWith("https://auth.openai.com/");
        });
        await Try("press the button, get an answer (with a pretend AI)", async () =>
        {
            using var web = new System.Net.HttpListener(); web.Prefixes.Add("http://localhost:48123/"); web.Start(); var body = "";
            _ = Task.Run(async () =>
            {
                while (web.IsListening)
                {
                    try
                    {
                        var c = await web.GetContextAsync(); body = await new StreamReader(c.Request.InputStream).ReadToEndAsync(); c.Response.ContentType = "text/event-stream";
                        await c.Response.OutputStream.WriteAsync("data: {\"choices\":[{\"delta\":{\"content\":\"Hold the line. Archers to the back.\"}}]}\n\ndata: [DONE]\n\n"u8.ToArray()); c.Response.Close();
                    }
                    catch (Exception e) when (e is System.Net.HttpListenerException or ObjectDisposedException) { return; }
                }
            });
            var s = engine.Settings; (s.Brain, s.CustomAddress) = ("custom", "http://localhost:48123"); s.Models["custom"] = "pretend"; var done = new TaskCompletionSource(); var words = new List<string>();
            engine.Answered += () => done.TrySetResult(); engine.Changed += () => { if (engine.Mood == Mood.Talking) lock (words) if (words.LastOrDefault() != engine.Words) words.Add(engine.Words); };
            Native.PressForTest(s.ButtonCode, true); await Task.Delay(120); Native.PressForTest(s.ButtonCode, false);
            var ok = await Task.WhenAny(done.Task, Task.Delay(30000)) == done.Task; report.Add($"      said: {string.Join(" | ", words)}   {engine.LastTiming}");
            return ok && words.SequenceEqual(["Hold the line.", "Archers to the back."]) && body.Contains("data:image/jpeg;base64,");
        });
        report.Add(bad == 0 ? "ALL GOOD" : bad + " FAILED"); File.WriteAllLines(Path.Combine(folder, "report.txt"), report); return bad;
    }

    static void Save(FrameworkElement e, string file, double scale)
    {
        var size = new Size(Math.Max(1, e.ActualWidth), Math.Max(1, e.ActualHeight)); var v = new DrawingVisual();
        using (var d = v.RenderOpen()) { d.DrawRectangle(new SolidColorBrush(Color.FromRgb(32, 30, 29)), null, new Rect(size)); d.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(size)); }
        var b = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); b.Render(v);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(file); png.Save(f);
    }
}
