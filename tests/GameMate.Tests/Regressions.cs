using GameMate;
using GameMate.App;
using System.Net;
using System.Runtime.InteropServices;
using Xunit;

public sealed class Regressions : IDisposable
{
    readonly string? previous = Environment.GetEnvironmentVariable("AIGAMEMATE_HOME");
    readonly string home = Path.Join(Path.GetTempPath(), "mate-regression-" + Guid.NewGuid().ToString("N"));
    const string Chunk = "data: {\"choices\":[{\"delta\":{\"content\":\"Ready.\"}}]}\n\n";
    const string Reply = Chunk + "data: [DONE]\n\n";

    public Regressions()
    {
        Environment.SetEnvironmentVariable("AIGAMEMATE_HOME", home);
        ScreenGrabber.Shots = 0;
        Native.Key = 0;
    }

    public void Dispose()
    {
        Native.Key = 0;
        ScreenGrabber.Capture = null;
        Environment.SetEnvironmentVariable("AIGAMEMATE_HOME", previous);
        if (Directory.Exists(home)) Directory.Delete(home, true);
    }

    static async Task Until(Func<bool> condition)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition()) await Task.Delay(10, stop.Token);
    }

    static async Task<string> Collect(IBrain brain, string text = "question", CancellationToken stop = default)
    {
        var answer = "";
        await foreach (var piece in brain.Ask(new("test", text, [1, 2, 3]), stop)) answer += piece;
        return answer;
    }

    static Engine NewEngine(FakeService server)
    {
        var e = new Engine();
        e.Settings.Brain = "custom";
        e.Settings.CustomAddress = server.Address;
        e.Settings.Models["custom"] = "mock";
        e.Settings.ShowWords = false;
        return e;
    }

    static async Task Press(Engine e)
    {
        Native.Key = e.Button.Code;
        await Until(() => e.Mic.Opened);
        Native.Key = 0;
        await Until(() => !e.Mic.Opened);
    }

    [Fact]
    public async Task A_quick_tap_waits_for_its_own_screenshot()
    {
        using var f = new FakeService(200, "text/event-stream", Reply);
        await using var e = NewEngine(f);
        using var release = new ManualResetEventSlim();
        ScreenGrabber.Capture = () =>
        {
            if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            return new("Test game", [10, 20, 30], false);
        };
        try
        {
            await Press(e);
            await Until(() => ScreenGrabber.Shots == 1 && e.Mood == Mood.Looking);
            Assert.Empty(f.Body);
        }
        finally { release.Set(); }
        await Until(() => e.Captions == "Ready.");
        Assert.Contains("data:image/jpeg;base64,ChQe", f.Body);
        Assert.Equal(1, ScreenGrabber.Shots);
    }

    [Fact]
    public async Task Second_press_stops_without_a_new_capture_or_request()
    {
        using var f = new FakeService(200, "text/event-stream", Reply);
        await using var e = NewEngine(f);
        await Press(e);
        await Until(() => e.Captions == "Ready.");
        Assert.Contains("data:image", f.Body);
        f.Body = "";
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        e.Button.Up += () => released.TrySetResult();
        Native.Key = e.Button.Code;
        await Until(() => e.Mood == Mood.Quiet);
        Native.Key = 0;
        await released.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, ScreenGrabber.Shots);
        Assert.Equal(1, e.Mic.Opens);
        Assert.Equal(Mood.Quiet, e.Mood);
        Assert.Empty(f.Body);
        await Press(e);
        await Until(() => e.Captions == "Ready.");
        Assert.Equal(2, ScreenGrabber.Shots);
    }

    [Theory, InlineData(0x1b), InlineData(0x78)]
    public async Task Learning_discards_held_press_and_closes_microphone(int key)
    {
        using var f = new FakeService(200, "text/event-stream", Reply);
        await using var e = NewEngine(f);
        var learned = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        e.Button.Learned += code => learned.TrySetResult(code);
        Native.Key = e.Button.Code;
        await Until(() => e.Mood == Mood.Listening);
        e.Busy = true;
        e.Button.Learn();
        Assert.False(e.Mic.Opened);
        Native.Key = 0;
        await Task.Delay(120);
        Native.Key = key;
        Assert.Equal(key == 0x1b ? 0x77 : key, await learned.Task.WaitAsync(TimeSpan.FromSeconds(3)));
        Native.Key = 0;
        e.Busy = false;
        Assert.Equal(Mood.Quiet, e.Mood);
        Assert.Empty(f.Body);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task Changing_permission_or_destination_invalidates_capture_even_if_restored(bool picture)
    {
        using var a = new FakeService(200, "text/event-stream", Reply);
        using var b = new FakeService(200, "text/event-stream", Reply);
        await using var e = NewEngine(a);
        Native.Key = e.Button.Code;
        await Until(() => e.Mic.Opened && ScreenGrabber.Shots == 1);
        if (picture) { e.Settings.SendPicture = false; e.Settings.SendPicture = true; }
        else { e.Settings.CustomAddress = b.Address; e.Settings.CustomAddress = a.Address; }
        Assert.False(e.Mic.Opened);
        Native.Key = 0;
        await Task.Delay(120);
        Assert.Empty(a.Body);
        Assert.Empty(b.Body);
        e.Settings.SendPicture = false;
        await Press(e);
        await Until(() => e.Captions == "Ready.");
        Assert.DoesNotContain("data:image", a.Body);
        Assert.Equal(1, ScreenGrabber.Shots);
    }

    [Fact]
    public async Task Speaker_failure_forces_text_even_with_captions_disabled()
    {
        var broken = new Speaker(() => throw new FriendlyException("No speakers"));
        await using var e = new Engine((_, _) => ([0.5f], 16000), broken);
        e.Settings.ShowWords = false;
        using var stop = new CancellationTokenSource();
        static async IAsyncEnumerable<string> Reply() { yield return "Caption"; await Task.CompletedTask; }
        var playing = e.Speak(Reply(), stop.Token);
        await Until(() => e.Captions == "Caption");
        Assert.Equal("Caption", e.Captions);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => playing);
    }

    [Fact]
    public async Task A_custom_key_belongs_only_to_its_service()
    {
        using var a = new FakeService(200, "application/json", "{\"data\":[]}");
        using var b = new FakeService(200, "application/json", "{\"data\":[]}");
        await using var e = NewEngine(a);
        var s = e.Settings;
        s.SetKey("custom", "first-key");
        s.Save();
        s.CustomAddress = a.Address + "/";
        await (await e.Brain(default)).Models(default);
        Assert.Equal("Bearer first-key", a.Auth);
        s.CustomAddress = b.Address;
        await (await e.Brain(default)).Models(default);
        Assert.Empty(b.Auth);
        s.CustomAddress = a.Address + "/different-path";
        Assert.Empty(s.Key("custom"));
        s = Settings.Load();
        Assert.Equal("first-key", s.Key("custom"));
        s.SetKey("custom", "");
        Assert.Empty(s.Key("custom"));
    }

    [Fact]
    public void Invalid_fields_use_safe_defaults_and_legacy_keys_are_not_forwarded()
    {
        File.WriteAllText(Paths.SettingsFile, """
            {"Models":null,"LockedKeys":{"custom":"YQ=="},"Brain":null,"Picture":null,"TalkingPicture":"old",
             "Voice":null,"Size":"Infinity","Volume":-1,"Speed":"NaN","OwnPersonality":null,"Color":null}
            """);
        var s = Settings.Load();
        Assert.Empty(s.Picture);
        Assert.Empty(s.TalkingPicture);
        Assert.Empty(s.Model("custom"));
        Assert.Empty(s.LockedKeys);
        Assert.Equal("jasper", s.Voice);
        Assert.Equal(220, s.Size);
        Assert.Equal(1, s.Speed);
        Assert.Equal(.1, s.Volume);
        Assert.Equal("#FF7A1A", s.Color);
    }

    [Theory, InlineData(""), InlineData("new.png")]
    public void Changing_the_avatar_removes_old_talking_picture(string next)
    {
        var s = new Settings { Picture = "one.png", TalkingPicture = "two.png" };
        s.ReplacePicture(next);
        Assert.Equal(next, s.Picture);
        Assert.Empty(s.TalkingPicture);
    }

    [Fact]
    public void History_is_scoped_and_a_stale_answer_cannot_undo_forgetting()
    {
        const string game = "Test game";
        var s = new Settings { Brain = "custom", CustomAddress = "https://one.example/v1" };
        var history = new GameMemory(game, s.Connection().HistoryScope);
        history.Learn("secret", "old answer");
        var pending = new GameMemory(game, s.Connection().HistoryScope);
        Assert.Contains("secret", pending.Ask("", false));
        s.CustomAddress = "https://two.example/v1";
        Assert.DoesNotContain("secret", new GameMemory(game, s.Connection().HistoryScope).Ask("", false));
        GameMemory.ForgetAll();
        pending.Learn("late", "must not restore old turns");
        Assert.DoesNotContain("secret", pending.Ask("", false));
        Assert.Empty(Directory.GetFiles(Paths.Memory));
    }

    [Fact]
    public async Task No_private_provider_text_in_logs_or_player_errors()
    {
        const string marker = "PRIVATE_BODY_123";
        using var f = new FakeService(400, "application/json", marker);
        await using var e = NewEngine(f);
        await Press(e);
        await Until(() => e.Mood == Mood.Talking);
        Assert.DoesNotContain(marker, e.Words);
        Assert.DoesNotContain(marker, File.ReadAllText(Paths.LogFile));
    }

    [Fact]
    public async Task A_stream_cut_short_is_not_saved_as_a_success()
    {
        using var f = new FakeService(200, "text/event-stream", Chunk);
        await using var e = NewEngine(f);
        await Press(e);
        await Until(() => e.Words.Contains("connection closed"));
        Assert.Empty(Directory.GetFiles(Paths.Memory));
    }

    [Fact]
    public async Task Finish_reason_is_a_valid_completion_without_done_marker()
    {
        using var f = new FakeService(200, "text/event-stream", Chunk + "data: {\"choices\":[{\"finish_reason\":\"stop\"}]}\n\n");
        await using var b = new OpenAiStyleBrain("local", f.Address, "", "model");
        Assert.Equal("Ready.", await Collect(b));
    }

    sealed class Stalled : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallStream()) });
    }

    [Fact]
    public async Task Timeout_also_covers_stalled_bodies_after_headers()
    {
        using var guard = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        await using var b = new OpenAiStyleBrain("test", "http://localhost", "", "model", new Stalled(), TimeSpan.FromMilliseconds(100));
        var error = await Assert.ThrowsAsync<FriendlyException>(() => Collect(b, stop: guard.Token));
        Assert.Contains("too long", error.Message);
        await Assert.ThrowsAsync<FriendlyException>(() => b.Models(guard.Token));
    }

    [Fact]
    public async Task Overlapping_helper_calls_have_distinct_answers_and_no_image_files()
    {
        var oldHelper = Environment.GetEnvironmentVariable("AIGAMEMATE_CODEX");
        var oldRoot = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        var name = OperatingSystem.IsWindows() ? "GameMate.HelperDouble.exe" : "GameMate.HelperDouble";
        Environment.SetEnvironmentVariable("AIGAMEMATE_CODEX", Path.Combine(AppContext.BaseDirectory, name));
        Environment.SetEnvironmentVariable("DOTNET_ROOT", Path.GetFullPath(Path.Join(RuntimeEnvironment.GetRuntimeDirectory(), "../../..")));
        try
        {
            using var guard = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await using var b = new CodexBrain("mock", false);
            var first = Collect(b, "first", guard.Token);
            var second = Collect(b, "second", guard.Token);
            Assert.Equal(["first", "second"], await Task.WhenAll(first, second));
            Assert.Empty(Directory.GetFiles(Paths.Temp, "*.jpg"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("AIGAMEMATE_CODEX", oldHelper);
            Environment.SetEnvironmentVariable("DOTNET_ROOT", oldRoot);
        }
    }

    [Fact]
    public void Startup_only_removes_abandoned_capture_names()
    {
        var old = Path.Join(Paths.Temp, Guid.NewGuid().ToString("N") + ".jpg");
        var other = Path.Join(Paths.Temp, "user.jpg");
        File.WriteAllText(old, "dummy");
        File.WriteAllText(other, "keep");
        Paths.CleanLegacyCaptures();
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(other));
    }
}
