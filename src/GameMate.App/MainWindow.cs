// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GameMate.App;

/// <summary>The only window. Every page says what it is for in plain words, and the mate can read that out loud.</summary>
sealed class MainWindow : Window
{
    static readonly SolidColorBrush Soft = Frozen("#B9B2AC"), Card = Frozen("#2A2726"), Good = Frozen("#7BC96F"), Accent = Frozen("#FF9A52"), Back = Frozen("#1D1B1A");
    static SolidColorBrush Frozen(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }

    readonly Engine engine; readonly AvatarWindow avatar; readonly ListBox menu = new() { BorderThickness = new(0), Background = Brushes.Transparent, FontSize = 16 };
    readonly StackPanel page = new() { Margin = new(32, 26, 32, 32), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
    readonly ScrollViewer scroll; readonly TextBlock explain = new() { TextWrapping = TextWrapping.Wrap, FontSize = 15, Foreground = Soft, Margin = new(0, 6, 0, 12) };
    readonly DispatcherTimer micTimer = new() { Interval = TimeSpan.FromMilliseconds(50) }; string open = ""; bool answered; CancellationTokenSource? signingIn; Task? fetching; double fetched; string fetchProblem = "";
    readonly Dictionary<string, (Action Build, Func<string> Explain)> pages; Settings S => engine.Settings;
    public IEnumerable<string> Pages => pages.Keys; public event Action? Hidden;

    public MainWindow(Engine e, AvatarWindow a)
    {
        engine = e; avatar = a; Title = Credits.App; Width = 980; Height = 740; MinWidth = 760; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Back; FontFamily = new("Segoe UI");
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/icon.ico"));
        pages = new()
        {
            ["Start here"] = (StartPage, () => $"Hi, I am your game mate. I float over your game and keep quiet until you press {S.ButtonName}. Tap it, and I look at your screen and tell you what I think. Hold it and talk, and I answer your question. Do these three things and we can play."),
            ["Brain"] = (BrainPage, () => "This is where I do my thinking. Pick an AI you already have. It gets one picture of your screen, and your question as text, only when you press the button."),
            ["Voice"] = (VoicePage, () => "Choose how I sound and which microphone I listen to. My voice and my ears run on this PC, so your voice never leaves it."),
            ["Personality"] = (PersonalityPage, () => "Choose who I am. I can be a friend, a grumpy old soldier, or anybody you describe."),
            ["Look"] = (LookPage, () => "Choose how I look and where I float. You can also put your own picture in my place. Clicks go straight through me, so I never get in the way of your game."),
            ["Button"] = (ButtonPage, () => "Choose a keyboard key, middle or side mouse button, or a button on the first Xbox-compatible controller. Triggers and Windows keys are unavailable. Your game still gets the button."),
            ["Game notes"] = (NotesPage, () => "Good notes make me much smarter. Tell me what the colors mean, what you are trying to do, and what I keep getting wrong. Each game has its own notes, and I read them every time."),
            ["About"] = (AboutPage, () => Credits.Line + " I am free, and all my code is public."),
        };
        foreach (var p in pages.Keys) menu.Items.Add(new ListBoxItem { Content = p, Padding = new(14, 9, 14, 9) });
        menu.SelectionChanged += (_, _) => { if (menu.SelectedItem is ListBoxItem i) Go((string)i.Content); };
        scroll = new() { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var left = new DockPanel { Width = 200, Margin = new(12, 18, 0, 12) }; var name = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(8, 0, 0, 16) };
        name.Children.Add(new Image { Source = Icon, Width = 34, Height = 34 }); name.Children.Add(new TextBlock { Text = Credits.App, FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new(10, 0, 0, 0), Foreground = Brushes.White });
        DockPanel.SetDock(name, Dock.Top); left.Children.Add(name); left.Children.Add(menu);
        var root = new DockPanel { Background = Back }; DockPanel.SetDock(left, Dock.Left); root.Children.Add(left); root.Children.Add(scroll); Content = root;
        engine.Answered += () => Dispatcher.InvokeAsync(() => { answered = true; if (open is "Start here" or "Button") Go(open); });
        engine.Button.Learned += code => Dispatcher.InvokeAsync(() =>
        {
            if (open == "Button") engine.Busy = false;
            S.ButtonCode = code;
            S.ButtonName = Native.KeyName(code);
            S.Save();
            if (open == "Button") Go("Button");
        });
        Closing += (_, x) => { x.Cancel = true; LeavePage(); Hide(); Hidden?.Invoke(); };
        micTimer.Tick += (_, _) => { if (micBar is not null) micBar.Value = engine.Mic.Level; };
        Go("Start here");
    }

    // ---------- small building blocks ----------
    static TextBlock Text(string t, double size = 14, Brush? color = null, bool bold = false) => new() { Text = t, FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = color ?? Brushes.White, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Margin = new(0, 2, 0, 6) };
    static Button Push(string t, Action f, bool main = false) { var b = new Button { Content = t, Padding = new(16, 8, 16, 8), Margin = new(0, 6, 10, 6), FontSize = 14 }; if (main) { b.Background = Accent; b.Foreground = Brushes.Black; b.FontWeight = FontWeights.SemiBold; } b.Click += (_, _) => f(); return b; }
    static WrapPanel Row(params UIElement[] all) { var w = new WrapPanel(); foreach (var a in all) w.Children.Add(a); return w; }
    static Border Box(params UIElement[] all) { var s = new StackPanel(); foreach (var a in all) s.Children.Add(a); return new Border { Child = s, Background = Card, CornerRadius = new(12), Padding = new(20, 14, 20, 14), Margin = new(0, 0, 0, 14) }; }
    void Add(params UIElement[] all) { foreach (var a in all) page.Children.Add(a); }

    UIElement Slide(string label, double from, double to, double now, Action<double> set, Func<double, string> show)
    {
        var t = Text($"{label}: {show(now)}"); var s = new Slider { Minimum = from, Maximum = to, Value = now, Width = 340, HorizontalAlignment = HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(s, label);
        s.ValueChanged += (_, e) => { set(e.NewValue); t.Text = $"{label}: {show(e.NewValue)}"; }; s.LostMouseCapture += (_, _) => S.Save(); s.LostKeyboardFocus += (_, _) => S.Save();
        var p = new StackPanel { Margin = new(0, 4, 0, 6) }; p.Children.Add(t); p.Children.Add(s); return p;
    }
    CheckBox Tick(string label, bool now, Action<bool> set) { var c = new CheckBox { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, FontSize = 14 }, IsChecked = now, Margin = new(0, 4, 0, 4) }; c.Click += (_, _) => { set(c.IsChecked == true); S.Save(); avatar.Fit(); }; return c; }

    public void Go(string name)
    {
        if (!pages.TryGetValue(name, out var p)) return;
        var same = open == name; if (!same) LeavePage(); open = name; page.Children.Clear();
        explain.Text = p.Explain(); if (explain.Parent is Panel old) old.Children.Remove(explain);
        Add(Text(name, 28, null, true), explain, Row(Push("Read this to me", () => _ = engine.Tell(p.Explain())))); p.Build();
        if (!same) scroll.ScrollToTop();
        foreach (ListBoxItem i in menu.Items) if ((string)i.Content == name && !i.IsSelected) menu.SelectedItem = i;
    }

    void LeavePage() { micTimer.Stop(); if (micBar is not null) { micBar = null; engine.Mic.Close(); } engine.Button.StopLearning(); engine.Busy = false; if (avatar.Moving) avatar.Moving = false; }

    /// <summary>First thing after the window opens.</summary>
    public async Task Begin()
    {
        if (!HasVoice) return;
        await engine.WarmUp();
        if (!engine.Speech.Ready && fetching is null) fetchProblem = "My voice or ears did not start. I can still show answers as text.";
        if (!S.Welcomed && Ready) { S.Welcomed = true; S.Save(); }
        if (open == "Start here") Go(open);
    }
    static bool HasVoice => Pieces.Voice.Ready() is not null && Pieces.Ears.Ready() is not null;
    bool Ready => engine.Speech.Ready && S.Brain.Length > 0;

    // ---------- Start here ----------
    void StartPage()
    {
        UIElement Step(int n, bool done, string title, string text, params UIElement[] extra)
        {
            var b = Box(Text((done ? "✓  " : n + ".  ") + title, 18, done ? Good : null, true), Text(text, 14, Soft)); foreach (var x in extra) ((StackPanel)b.Child).Children.Add(x); return b;
        }
        if (engine.Speech.Ready) Add(Step(1, true, "My voice and ears are here", "They run on this PC."));
        else if (fetching is { IsCompleted: false }) { var bar = new ProgressBar { Height = 8, Maximum = 1, Value = fetched, Margin = new(0, 8, 0, 8) }; fetchBar = bar; Add(Step(1, false, "Getting my voice and ears", "This happens once. You can do step 2 while you wait.", bar)); }
        else if (HasVoice && fetchProblem.Length == 0) Add(Step(1, false, "Starting my voice and ears", "I am checking that they work on this PC."));
        else if (HasVoice) Add(Step(1, false, "My voice or ears did not start", fetchProblem, Row(Push("Retry", FetchVoice, true))));
        else Add(Step(1, false, "Get my voice and ears", fetchProblem.Length > 0 ? fetchProblem : "One download of about 150 MB, from the sherpa-onnx project on GitHub. Until then I can only write.", Row(Push("Download", FetchVoice, true))));

        var brain = BrainCatalog.Find(S.Brain);
        Add(brain is null ? Step(2, false, "Pick a brain", "Use an AI you already have: ChatGPT, Claude, Gemini, Grok, or a free one that runs on this PC.", Row(Push("Pick a brain", () => Go("Brain"), true)))
            : Step(2, true, "My brain is " + brain.Name, "You can change it whenever you like.", Row(Push("Change it", () => Go("Brain")))));
        Add(Step(3, answered, answered ? "It works!" : "Try me", answered ? $"{engine.LastTiming} Go and play. I will be right here."
            : $"Tap {S.ButtonName} and I will tell you what is on your screen. Then hold {S.ButtonName}, ask me something, and let go."));
        Add(Box(Text("If I only see black", 16, null, true), Text("Set your game to \"borderless window\" (sometimes called \"windowed fullscreen\") in its video settings. Then I can see it, and you can see me.", 14, Soft),
            Text("If the button does nothing in one game", 16, null, true), Text("That game probably runs as administrator. Close me, right-click my file and choose \"Run as administrator\".", 14, Soft),
            Text("Online games", 16, null, true), Text("I only take a picture and talk. I never touch the game or press anything for you. Some competitive games have rules against outside help, so check the rules before you use me there.", 14, Soft)));
    }

    ProgressBar? fetchBar;
    void FetchVoice()
    {
        if (fetching is { IsCompleted: false }) return;
        fetchProblem = ""; fetched = 0; fetching = Get(); Go("Start here");
        async Task Get()
        {
            await Task.Yield();
            try
            {
                double total = Pieces.Voice.Bytes + Pieces.Ears.Bytes, share = Pieces.Voice.Bytes / total;
                await Pieces.Voice.Fetch(new Progress<double>(p => Show(p * share)), default); await Pieces.Ears.Fetch(new Progress<double>(p => Show(share + p * (1 - share))), default);
                await Task.Run(() => { engine.Speech.LoadVoice(S.Voice); engine.Speech.LoadEars(); });
            }
            catch (Exception e) { Log.Error("download", e); fetchProblem = e is FriendlyException ? e.Message : "That did not work. Try again."; }
            fetching = null; if (open == "Start here") Go(open);
            if (fetchProblem.Length == 0 && !S.Welcomed) { S.Welcomed = true; S.Save(); await engine.Tell(pages["Start here"].Explain()); }
        }
        void Show(double p) { fetched = p; if (fetchBar is not null) fetchBar.Value = p; }
    }

    // ---------- Brain ----------
    void BrainPage()
    {
        var choices = Row();
        foreach (var x in BrainCatalog.All) choices.Children.Add(Push((x.Id == S.Brain ? "✓ " : "") + x.Name, () => { if (x.Id == S.Brain) return; signingIn?.Cancel(); S.Brain = x.Id; S.Save(); Go("Brain"); }, x.Id == S.Brain));
        Add(Text("Which AI do you have?", 16, null, true), choices);
        var c = BrainCatalog.Find(S.Brain); if (c is null) return;

        var status = Text("", 14, Soft); var box = Box(Text(c.Name, 18, null, true), Text(c.Explain, 14, Soft)); var inside = (StackPanel)box.Child; Add(box);
        var models = new ComboBox { Width = 340, IsEditable = true, Text = S.Model(c.Id) is { Length: > 0 } m ? m : c.DefaultModel, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 14, Margin = new(0, 2, 0, 8) }; System.Windows.Automation.AutomationProperties.SetName(models, "Model");
        void Keep() { var t = models.Text.Trim(); if (t == S.Model(c.Id) || (t == c.DefaultModel && S.Model(c.Id).Length == 0)) return; engine.Hush(); S.Models[c.Id] = t; S.Save(); }
        models.LostKeyboardFocus += (_, _) => Keep(); models.DropDownClosed += (_, _) => Keep();

        async void Do(string busy, Func<IBrain, CancellationToken, Task<string>> f)
        {
            status.Foreground = Soft; status.Text = busy; using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            void Cancel() => stop.Cancel();
            S.ConnectionChanged += Cancel;
            try
            {
                var result = await f(await engine.Brain(stop.Token), stop.Token);
                if (!stop.IsCancellationRequested) { status.Text = result; status.Foreground = Good; }
            }
            catch (OperationCanceledException) { status.Text = "Request stopped or timed out."; }
            catch (Exception e) { status.Text = e is FriendlyException ? e.Message : "That did not work. Try again."; status.Foreground = Accent; Log.Error("brain page", e); }
            finally { S.ConnectionChanged -= Cancel; }
        }
        void LoadModels() => Do("Asking which models you can use...", async (b, stop) =>
        {
            var all = await b.Models(stop); stop.ThrowIfCancellationRequested(); var now = models.Text; models.Items.Clear(); foreach (var x in all) models.Items.Add(x); models.Text = now;
            return all.Count == 0 ? "It answered, but it has no models yet." : now.Length == 0 && c.SignIn != SignIn.ChatGpt ? $"Connected. It has {all.Count} models. Pick one that can see pictures." : $"Connected. {all.Count} models to choose from.";
        });
        void Test() { Keep(); Do("Asking it to say hello...", async (b, stop) => { var t = ""; await foreach (var x in b.Ask(new(Personalities.Persona(S), "Say hello to the player in one short sentence.", null), stop)) t += x; stop.ThrowIfCancellationRequested(); if (string.IsNullOrWhiteSpace(t)) throw new FriendlyException("I got an empty answer. Try a different model."); _ = engine.Tell(Sentences.Clean(t)); return "It works. It said: " + Sentences.Clean(t); }); }

        if (c.SignIn == SignIn.ChatGpt) { ChatGpt(inside, status, LoadModels); }
        else
        {
            if (c.SignIn is SignIn.Key or SignIn.Custom)
            {
                var key = new PasswordBox { Width = 440, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 14 };
                System.Windows.Automation.AutomationProperties.SetName(key, "Key");
                var label = Text("");
                var forget = Push("Forget key", () => { S.SetKey(c.Id, ""); S.Save(); Go("Brain"); });
                void RefreshKey()
                {
                    key.Clear();
                    var has = S.Key(c.Id).Length > 0;
                    label.Text = has ? "Key saved and encrypted on this PC. Paste a new one to replace it." : "Key";
                    forget.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
                }
                if (c.SignIn == SignIn.Custom)
                {
                    var at = new TextBox { Text = S.CustomAddress, Width = 440, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 14 };
                    System.Windows.Automation.AutomationProperties.SetName(at, "Address");
                    at.TextChanged += (_, _) => { engine.Busy = true; key.Clear(); };
                    at.LostKeyboardFocus += (_, _) =>
                    {
                        var before = S.CustomAddress;
                        S.CustomAddress = at.Text;
                        engine.Busy = false;
                        if (S.CustomAddress == before) return;
                        S.Save();
                        status.Text = "";
                        models.Items.Clear();
                        RefreshKey();
                    };
                    inside.Children.Add(Text("Address (each service has its own saved key)"));
                    inside.Children.Add(at);
                }
                RefreshKey();
                inside.Children.Add(label);
                inside.Children.Add(key);
                var row = Row(Push("Save key", () =>
                {
                    if (key.Password.Trim().Length == 0) return;
                    try { S.SetKey(c.Id, key.Password); S.Save(); RefreshKey(); LoadModels(); }
                    catch (FriendlyException error) { status.Text = error.Message; status.Foreground = Accent; }
                }, true));
                if (c.KeyPage.Length > 0) row.Children.Add(Push("Get a key", () => Program.OpenLink(c.KeyPage)));
                row.Children.Add(forget);
                inside.Children.Add(row);
            }
            else inside.Children.Add(Row(Push("Get " + c.Name.Split(' ')[0] + (c.Id == "lmstudio" ? " Studio" : ""), () => Program.OpenLink(c.KeyPage))));
        }
        inside.Children.Add(Text(c.SignIn == SignIn.ChatGpt ? "Model (leave empty and I pick a quick one)" : "Model")); inside.Children.Add(models);
        inside.Children.Add(Row(Push("Show models", LoadModels), Push("Test it", Test, true))); inside.Children.Add(status);
        if (c.SignIn == SignIn.ChatGpt) inside.Children.Add(Tick("Fast lane: quicker answers, but uses your ChatGPT allowance faster", S.FastLane, x => S.FastLane = x));
        Add(Box(Tick("Let me see the screen", S.SendPicture, x => S.SendPicture = x), Text("Turn this off to skip pictures. I still send the app name, your question, game notes and recent conversation with this AI.", 13, Soft)));
    }

    void ChatGpt(StackPanel to, TextBlock status, Action loadModels)
    {
        var bar = new ProgressBar { Height = 8, Maximum = 1, Visibility = Visibility.Collapsed, Margin = new(0, 8, 0, 8) }; var row = Row(); to.Children.Add(row); to.Children.Add(bar);
        void Buttons(string? who)
        {
            row.Children.Clear();
            if (who is null) row.Children.Add(Push(Pieces.Codex.Ready() is null ? "Sign in (gets a 100 MB helper from OpenAI first)" : "Sign in", SignInNow, true));
            else row.Children.Add(Push("Sign out", async () => { try { engine.Hush(); if (await engine.Brain(default) is CodexBrain b) await b.SignOut(default); Buttons(null); status.Text = "Signed out."; } catch (FriendlyException e) { status.Text = e.Message; } }));
        }
        async void SignInNow()
        {
            signingIn?.Cancel(); var mine = signingIn = new CancellationTokenSource(TimeSpan.FromMinutes(10)); status.Foreground = Soft;
            try
            {
                if (Pieces.Codex.Ready() is null) { status.Text = "Getting OpenAI's helper..."; bar.Visibility = Visibility.Visible; await Pieces.Codex.Fetch(new Progress<double>(p => bar.Value = p), mine.Token); bar.Visibility = Visibility.Collapsed; }
                if (await engine.Brain(mine.Token) is not CodexBrain b) return;
                if (await b.Account(mine.Token) is null) { status.Text = "Finish signing in on the page that just opened in your browser."; await b.SignIn(Program.OpenLink, mine.Token); }
                Buttons("yes"); loadModels(); _ = engine.WarmUp();
            }
            catch (OperationCanceledException) { status.Text = "Sign-in stopped. Press the button to try again."; }
            catch (Exception e) { Log.Error("sign-in", e); status.Foreground = Accent; status.Text = e is FriendlyException ? e.Message : "That did not work. Try again."; }
            finally { bar.Visibility = Visibility.Collapsed; }
        }
        async void Check()
        {
            if (Pieces.Codex.Ready() is null) return;
            try { if (await engine.Brain(default) is CodexBrain b && await b.Account(default) is { } who) { Buttons(who); if (status.Text.Length == 0) { status.Text = "Signed in."; status.Foreground = Good; } } }
            catch (Exception e) { Log.Error("account check", e); }
        }
        Buttons(null); Check();
    }

    // ---------- Voice ----------
    ProgressBar? micBar;
    void VoicePage()
    {
        var list = new StackPanel(); var note = Text("Press a name to hear it.", 14, Soft); list.Children.Add(Text("Voices", 18, null, true)); list.Children.Add(note);
        foreach (var set in Speech.Voices.GroupBy(v => v.Pack))
        {
            var row = Row(); var need = set.Key == Pieces.British && set.Key.Ready() is null;
            if (need) row.Children.Add(Push("Get four British voices (100 MB, for fast PCs)", async () =>
            {
                try { await set.Key.Fetch(new Progress<double>(p => note.Text = $"Getting them: {p:P0}"), default); if (open == "Voice") Go("Voice"); } catch (FriendlyException e) { note.Text = e.Message; }
            }));
            else foreach (var v in set) row.Children.Add(Push((v.Id == S.Voice ? "✓ " : "") + v.Name + "\n" + v.Explain, () =>
            {
                if (Pieces.Voice.Ready() is null) { note.Text = "Get my voice on the Start here page first."; return; }
                S.Voice = v.Id; S.Save(); Go("Voice"); _ = engine.Tell($"Hi, I am {v.Name}. Ready when you are.");
            }));
            list.Children.Add(row);
        }
        Add(new Border { Child = list, Background = Card, CornerRadius = new(12), Padding = new(20, 14, 20, 14), Margin = new(0, 0, 0, 14) });
        Add(Box(Slide("Speed", .7, 1.5, S.Speed, x => S.Speed = x, x => $"{x:0.0}×"), Slide("Loudness", .1, 1.5, S.Volume, x => S.Volume = x, x => $"{x:P0}"), Tick("Show my words on screen", S.ShowWords, x => S.ShowWords = x)));

        var mics = new ComboBox { Width = 340, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 14 }; System.Windows.Automation.AutomationProperties.SetName(mics, "Microphone"); foreach (var (id, name) in Mic.All()) mics.Items.Add(new ComboBoxItem { Content = name, Tag = id, IsSelected = id == S.Microphone });
        mics.SelectionChanged += (_, _) => { if (mics.SelectedItem is ComboBoxItem i) { S.Microphone = (int)i.Tag; S.Save(); } };
        var said = Text("", 14, Soft); var bar = new ProgressBar { Height = 10, Maximum = 1, Margin = new(0, 8, 0, 4), Width = 340, HorizontalAlignment = HorizontalAlignment.Left }; Button? test = null;
        test = Push("Test my microphone", async () =>
        {
            if (Pieces.Ears.Ready() is null) { said.Text = "Get my ears on the Start here page first."; return; }
            if (micBar is not null) return;
            try { engine.Busy = true; engine.Mic.Open(S.Microphone); } catch (FriendlyException e) { said.Text = e.Message; engine.Busy = false; return; }
            micBar = bar; micTimer.Start(); test!.Content = "Say something..."; await Task.Delay(4000); if (micBar != bar) return;
            micTimer.Stop(); micBar = null; bar.Value = 0; var sound = engine.Mic.Close(); engine.Busy = false; test.Content = "Test my microphone";
            var t = await Task.Run(() => engine.Speech.Hear(sound)); said.Text = t.Length > 0 ? "I heard: " + t : "I did not hear anything. Pick another microphone and try again.";
        });
        Add(Box(Text("Microphone", 18, null, true), mics, bar, Row(test), said, Text("I understand English for now.", 13, Soft)));
    }

    // ---------- Personality ----------
    void PersonalityPage()
    {
        var own = new TextBox { Text = S.OwnPersonality, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120, FontSize = 14, Margin = new(0, 6, 0, 6) }; System.Windows.Automation.AutomationProperties.SetName(own, "Your own personality");
        own.LostKeyboardFocus += (_, _) => { S.OwnPersonality = own.Text; S.Save(); }; var stack = new StackPanel();
        foreach (var p in Personalities.All)
        {
            var r = new RadioButton { Content = new TextBlock { Text = p.Name, FontSize = 16 }, IsChecked = p.Id == S.Personality, GroupName = "who", Margin = new(0, 6, 0, 0) }; stack.Children.Add(r);
            if (p.Text.Length > 0) { var t = Text(p.Text, 13, Soft); t.Margin = new(28, 0, 0, 6); stack.Children.Add(t); }
            r.Checked += (_, _) => { S.Personality = p.Id; S.Save(); own.IsEnabled = p.Id == "own"; };
        }
        own.IsEnabled = S.Personality == "own"; stack.Children.Add(own); stack.Children.Add(Text("Example: You are a 900 year old elf who fought in every war and complains about the food.", 13, Soft));
        Add(new Border { Child = stack, Background = Card, CornerRadius = new(12), Padding = new(20, 14, 20, 14) });
    }

    // ---------- Look ----------
    void LookPage()
    {
        void Fresh() { S.Save(); avatar.Fit(); }
        var colors = Row(); foreach (var (name, c) in new[] { ("Orange", "#FF7A1A"), ("Red", "#E5383B"), ("Green", "#3FB950"), ("Teal", "#18B7B0"), ("Blue", "#3B82F6"), ("Pink", "#F062A6"), ("Gold", "#E0A82E"), ("Silver", "#AEB4BA") })
        { var b = Push(S.Color == c ? "✓" : " ", () => { S.Color = c; Fresh(); Go("Look"); }); b.Width = 52; b.Height = 40; b.Background = Frozen(c); b.Foreground = Brushes.Black; b.ToolTip = name; System.Windows.Automation.AutomationProperties.SetName(b, name); colors.Children.Add(b); }
        Add(Box(Text("Color", 18, null, true), colors, Slide("Size", 110, 420, S.Size, x => { S.Size = x; avatar.Fit(); }, x => $"{x:0}"), Tick("Always float on screen (off: I only appear when you press the button)", S.AlwaysFloating, x => S.AlwaysFloating = x)));

        Button? move = null; move = Push(avatar.Moving ? "Done, stay there" : "Move me", () => { avatar.Moving = !avatar.Moving; move!.Content = avatar.Moving ? "Done, stay there" : "Move me"; }, true);
        Add(Box(Text("Place", 18, null, true), Text("Press this, drag me where you want me, then press it again.", 14, Soft), Row(move, Push("Back to the usual place", () => { if (avatar.Moving) avatar.Moving = false; S.X = S.Y = double.NaN; S.Save(); avatar.Place(); Go("Look"); }))));

        UIElement Slot(string title, string text, string now, Action<string> set)
        {
            var well = new Border { Width = 130, Height = 130, CornerRadius = new(12), Background = Back, BorderBrush = Soft, BorderThickness = new(1), AllowDrop = true, Margin = new(0, 6, 16, 6), HorizontalAlignment = HorizontalAlignment.Left };
            well.Child = AvatarView.Load(now) is { } pic ? new Image { Source = pic, Margin = new(6) } : new TextBlock { Text = "Drop a picture here", TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Soft, Margin = new(10) };
            void Use(string f)
            {
                if (AvatarView.Load(f) is null) { MessageBox.Show(this, "I can't open that file. Use a PNG or JPG picture.", Credits.App); return; }
                try { var copy = Path.Combine(Paths.Home, title.Contains("talk") ? "talking-" : "picture-") + DateTime.Now.Ticks + Path.GetExtension(f); File.Copy(f, copy, true); set(copy); Fresh(); Go("Look"); } catch (IOException e) { MessageBox.Show(this, e.Message, Credits.App); }
            }
            well.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f) Use(f[0]); };
            return Box(Text(title, 18, null, true), Text(text, 14, Soft), well, Row(Push("Choose a picture", () => { var d = new Microsoft.Win32.OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif" }; if (d.ShowDialog(this) == true) Use(d.FileName); }), Push("Take it out", () => { set(""); Fresh(); Go("Look"); })));
        }
        Add(Slot("Your own picture", "Put any picture here and it floats instead of me. A PNG with a see-through background looks best.", S.Picture, S.ReplacePicture));
        if (S.Picture.Length > 0) Add(Slot("The same picture talking", "Optional: the same character with an open mouth. I switch between the two while I speak.", S.TalkingPicture, f => S.TalkingPicture = f));
    }

    // ---------- Button ----------
    void ButtonPage()
    {
        var now = Text(S.ButtonName, 30, Accent, true); var note = Text("", 14, Soft); Button? b = null;
        b = Push("Change it", () => { if (engine.Busy) return; engine.Busy = true; note.Text = "Press a key, middle or side mouse button, or a button on your first Xbox-compatible controller. Escape keeps the old one."; engine.Button.Learn(); }, true);
        b.Focusable = false; Add(Box(Text("My button is", 14, Soft), now, Row(b), note));
        Add(Box(Text("Tap: I look", 16, null, true), Text("A quick press. You will see an eye, and I tell you what I think of your screen.", 14, Soft), Text("Hold: I listen", 16, null, true), Text("Hold it, talk, let go. The bars move with your voice.", 14, Soft),
            Text("Press again: I stop", 16, null, true), Text("If I talk too long, press the button and I drop it.", 14, Soft)));
        if (engine.LastTiming.Length > 0) Add(Text("Last answer: " + engine.LastTiming, 13, Soft));
    }

    // ---------- Notes ----------
    void NotesPage()
    {
        var files = Directory.GetFiles(Paths.Notes, "*.txt").Order().ToList(); var last = engine.Game;
        if (last.Length > 0 && last is not ("Trying things out" or "Windows desktop" or "Unknown game")) Add(Box(Text("Last seen: " + last, 18, null, true), Row(Push("Write notes for this game", () => { Program.OpenLink(new GameMemory(last).EnsureNotes()); Go("Game notes"); }, true))));
        else Add(Box(Text("Press my button once inside a game, then come back here. I will make a notes page for it.", 14, Soft)));
        var list = Box(Text("Games I have notes for", 18, null, true)); var inside = (StackPanel)list.Child;
        if (files.Count == 0) inside.Children.Add(Text("None yet.", 14, Soft)); foreach (var f in files) inside.Children.Add(Row(Push(Path.GetFileNameWithoutExtension(f), () => Program.OpenLink(f))));
        inside.Children.Add(Row(Push("Open the folder", () => Program.OpenLink(Paths.Notes)))); Add(list);
        var forgot = Text("", 14, Good); Add(Box(Text("What I remember", 18, null, true), Text("I store up to eight exchanges per game and AI on this PC. I include the last 12 hours of that history when you ask the same AI. Game notes are shared across AIs.", 14, Soft), Row(Push("Forget it all", () => { engine.Hush(); GameMemory.ForgetAll(); forgot.Text = "Forgotten."; })), forgot));
    }

    // ---------- About ----------
    void AboutPage()
    {
        Add(Box(Text(Credits.Line, 18, Accent, true), Text(Credits.Independent, 14, Soft)));
        Add(Box(Text("Where things go", 18, null, true),
            Text("Your voice: turned into words on this PC. The sound is never saved or sent.", 14, Soft),
            Text("When you ask, your AI gets the app name, question, game notes, recent history with that AI and, if enabled, a screen picture. I do not save the picture.", 14, Soft),
            Text("Your keys: encrypted by Windows for your user account.", 14, Soft), Text("Me: no ads, no tracking, no account.", 14, Soft)));
        Add(Box(Text("Built with", 18, null, true), Text(".NET and WPF by Microsoft; sherpa-onnx, Moonshine, KittenTTS and Kokoro for hearing and speaking; NAudio; SharpZipLib; the Anthropic C# library; and OpenAI's Codex app-server for ChatGPT sign-in.", 14, Soft),
            Row(Push("Open my folder", () => Program.OpenLink(Paths.Home)), Push("Open the log", () => { if (!File.Exists(Paths.LogFile)) Log.Write("log started"); Program.OpenLink(Paths.LogFile); }))));
    }
}
