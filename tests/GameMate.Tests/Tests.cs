// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Net;
using System.Text;
using System.Text.Json;
using GameMate;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

public static class Start
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    public static void Init()
    {
        if (Environment.GetEnvironmentVariable("AIGAMEMATE_HOME") is null)
            Environment.SetEnvironmentVariable("AIGAMEMATE_HOME", Path.Combine(Path.GetTempPath(), "aigamemate-tests-" + Guid.NewGuid().ToString("N")));
    }
}

/// <summary>A tiny pretend AI service, so the brains can be tested without an account.</summary>
sealed class FakeService : IDisposable
{
    readonly HttpListener http = new(); public string Address { get; } public string Body = "", Path = "", Auth = "", Headers = "";
    public FakeService(int code, string type, string reply)
    {
        var l = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); l.Start(); var port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
        Address = $"http://localhost:{port}"; http.Prefixes.Add(Address + "/"); http.Start();
        _ = Task.Run(async () =>
        {
            while (http.IsListening)
            {
                HttpListenerContext c; try { c = await http.GetContextAsync(); } catch (Exception) { return; }
                Path = c.Request.Url!.PathAndQuery; Auth = c.Request.Headers["Authorization"] ?? c.Request.Headers["x-api-key"] ?? ""; Headers = string.Join("\n", c.Request.Headers.AllKeys.Select(k => k + ": " + c.Request.Headers[k]));
                Body = await new StreamReader(c.Request.InputStream).ReadToEndAsync();
                c.Response.StatusCode = code; c.Response.ContentType = type;
                var b = Encoding.UTF8.GetBytes(reply); await c.Response.OutputStream.WriteAsync(b); c.Response.Close();
            }
        });
    }
    public void Dispose() => http.Close();
}

public class SentenceTests
{
    static async IAsyncEnumerable<string> Chop(string s, int n) { for (var i = 0; i < s.Length; i += n) { await Task.Yield(); yield return s[i..Math.Min(s.Length, i + n)]; } }

    [Theory, InlineData(1), InlineData(3), InlineData(500)]
    public async Task Splits_the_same_way_however_it_arrives(int size)
    {
        var got = new List<string>();
        await foreach (var s in Sentences.Split(Chop("**Hold the line!** Dr. Smith is at 3.5 health. Is that \"bad?\" Yes\n- run", size))) got.Add(s);
        Assert.Equal(["Hold the line!", "Dr. Smith is at 3.5 health.", "Is that \"bad?\"", "Yes", "run"], got);
    }

    [Fact] public async Task Nothing_in_nothing_out() { await foreach (var _ in Sentences.Split(Chop("  \n ", 1))) Assert.Fail("said something"); }
}

public class OpenAiStyleTests
{
    static async Task<string> All(IBrain b, byte[]? jpeg = null) { var t = ""; await foreach (var p in b.Ask(new("be brief", "hello", jpeg), default)) t += p; return t; }
    static string Chunk(string t) => "data: " + JsonSerializer.Serialize(new { choices = new[] { new { delta = new { content = t } } } }) + "\n\n";

    [Fact]
    public async Task Streams_text_and_sends_the_picture()
    {
        using var f = new FakeService(200, "text/event-stream", ": hi\n\n" + Chunk("Push ") + Chunk("left.") + "data: {\"choices\":[]}\n\ndata: [DONE]\n\n");
        await using var b = new OpenAiStyleBrain("Test", f.Address + "/v1/", "k1", "m1");
        Assert.Equal("Push left.", await All(b, [1, 2, 3]));
        Assert.Equal("/v1/chat/completions", f.Path); Assert.Equal("Bearer k1", f.Auth);
        Assert.Contains("data:image/jpeg;base64,AQID", f.Body); Assert.Contains("\"model\":\"m1\"", f.Body);
    }

    [Theory, InlineData(401, "key"), InlineData(404, "model"), InlineData(429, "limit"), InlineData(402, "credit"), InlineData(500, "problem")]
    public async Task Problems_are_in_plain_english(int code, string word)
    {
        using var f = new FakeService(code, "application/json", "{\"error\":\"x\"}");
        await using var b = new OpenAiStyleBrain("Test", f.Address, "k", "m");
        Assert.Contains(word, (await Assert.ThrowsAsync<FriendlyException>(() => All(b))).Message);
    }

    [Fact]
    public async Task Lists_models()
    {
        using var f = new FakeService(200, "application/json", "{\"data\":[{\"id\":\"b\"},{\"id\":\"a\"}]}");
        await using var b = new OpenAiStyleBrain("Test", f.Address, "", "");
        Assert.Equal(["a", "b"], await b.Models(default));
    }

    [Fact] public async Task Says_when_a_local_ai_is_not_running() { await using var b = new OpenAiStyleBrain("Ollama", "http://localhost:1", "", "m"); Assert.Contains("running", (await Assert.ThrowsAsync<FriendlyException>(() => All(b))).Message); }
    [Fact] public void Never_sends_a_key_unprotected() => Assert.Throws<FriendlyException>(() => new OpenAiStyleBrain("x", "http://example.com/v1", "key", "m"));
    [Fact] public void Rejects_a_bad_address() => Assert.Throws<FriendlyException>(() => new OpenAiStyleBrain("x", "hello", "", "m"));
}

public class ClaudeTests
{
    static string Event(string type, object o) => $"event: {type}\ndata: {JsonSerializer.Serialize(o)}\n\n";
    static string Reply(string stop) =>
        Event("message_start", new { type = "message_start", message = new { id = "m", type = "message", role = "assistant", model = "claude-opus-5-5", content = Array.Empty<object>(), stop_reason = (string?)null, stop_sequence = (string?)null, usage = new { input_tokens = 1, output_tokens = 1 } } })
        + Event("content_block_start", new { type = "content_block_start", index = 0, content_block = new { type = "text", text = "" } })
        + Event("content_block_delta", new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text = "Fall back." } })
        + Event("content_block_stop", new { type = "content_block_stop", index = 0 })
        + Event("message_delta", new { type = "message_delta", delta = new { stop_reason = stop, stop_sequence = (string?)null }, usage = new { output_tokens = 3 } })
        + Event("message_stop", new { type = "message_stop" });

    [Fact]
    public async Task Streams_text_and_sends_the_picture()
    {
        using var f = new FakeService(200, "text/event-stream", Reply("end_turn"));
        await using var b = new ClaudeBrain("sk-ant-api03-test", "claude-opus-5-5", f.Address); var t = "";
        await foreach (var p in b.Ask(new("be brief", "hello", [1, 2, 3]), default)) t += p;
        Assert.Equal("Fall back.", t);
        using var d = JsonDocument.Parse(f.Body); var r = d.RootElement;
        Assert.Equal("low", r.GetProperty("output_config").GetProperty("effort").GetString()); Assert.Equal("default", r.GetProperty("fallbacks").GetString());
        Assert.Equal("AQID", r.GetProperty("messages")[0].GetProperty("content")[0].GetProperty("source").GetProperty("data").GetString());
    }

    [Fact]
    public async Task A_refusal_is_explained()
    {
        using var f = new FakeService(200, "text/event-stream", Reply("refusal"));
        await using var b = new ClaudeBrain("k", "claude-opus-5-5", f.Address);
        await Assert.ThrowsAsync<FriendlyException>(async () => { await foreach (var _ in b.Ask(new("p", "q", null), default)) { } });
    }

    [Fact]
    public async Task A_bad_key_is_explained()
    {
        using var f = new FakeService(401, "application/json", "{\"type\":\"error\",\"error\":{\"type\":\"authentication_error\",\"message\":\"no\"}}");
        await using var b = new ClaudeBrain("k", "claude-opus-5-5", f.Address);
        var e = await Assert.ThrowsAsync<FriendlyException>(async () => { await foreach (var _ in b.Ask(new("p", "q", null), default)) { } });
        Assert.Contains("key", e.Message);
    }
}

public class KeepingTests
{
    [Fact]
    public void Settings_survive_and_the_key_is_not_in_plain_sight()
    {
        var s = new Settings { Brain = "openai", X = 12 }; s.SetKey("openai", " secret-123 "); s.Save();
        Assert.DoesNotContain("secret-123", File.ReadAllText(Paths.SettingsFile));
        var t = Settings.Load(); Assert.Equal("secret-123", t.Key("openai")); Assert.Equal(12, t.X); Assert.True(double.IsNaN(t.Y));
    }

    [Fact] public void Broken_settings_do_not_stop_the_app() { File.WriteAllText(Paths.SettingsFile, "{oops"); Assert.Equal("", Settings.Load().Brain); }

    [Fact]
    public void Notes_and_memory_reach_the_ai()
    {
        var m = new GameMemory("Total War: ATTILA"); File.WriteAllText(m.EnsureNotes(), "# hidden\nMy goal is Rome.");
        m.Learn("where to?", "Head west.");
        var ask = new GameMemory("Total War: ATTILA").Ask("and now?", true);
        Assert.Contains("My goal is Rome.", ask); Assert.DoesNotContain("hidden", ask); Assert.Contains("Head west.", ask); Assert.EndsWith("and now?", ask);
        GameMemory.ForgetAll(); Assert.DoesNotContain("Head west.", new GameMemory("Total War: ATTILA").Ask("", true));
    }

    [Theory, InlineData("..\\..\\evil"), InlineData("CON"), InlineData("  "), InlineData("a/b:c*?")]
    public void Odd_game_names_stay_in_the_notes_folder(string name)
        => Assert.Equal(Path.GetFullPath(Paths.Notes), Path.GetFullPath(Path.GetDirectoryName(new GameMemory(name).EnsureNotes())!));

    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Total War WARHAMMER II\Warhammer2.exe", "Warhammer", "x", "Warhammer2", "Total War WARHAMMER II")]
    [InlineData(@"C:\Games\Foo\Foo-Win64-Shipping.exe", "Unreal Engine", "", "Foo-Win64-Shipping", "Foo")]
    [InlineData(@"C:\Program Files\Epic Games\Some Game\bin\a.exe", null, null, "a", "Some Game")]
    [InlineData(@"C:\x\hl2.exe", "Half-Life 2", null, "hl2", "Half-Life 2")]
    [InlineData(@"C:\x\javaw.exe", "OpenJDK Platform 21", "OpenJDK Platform binary", "javaw", "Java game")]
    [InlineData("", null, null, "Warhammer2", "Warhammer2")]
    public void Games_get_their_real_names(string path, string? product, string? description, string process, string expected)
        => Assert.Equal(expected, GameName.Pick(path, product, description, process));

    [Theory, InlineData("Total War WARHAMMER II"), InlineData("Warhammer2"), InlineData("Attila"), InlineData("Total War Attila")]
    public void Total_War_notes_load(string game) => Assert.Contains("green bars", new GameMemory(game).Ask("", true));

    [Fact] public void No_brain_yet_is_explained() => Assert.Contains("Brain", Assert.Throws<FriendlyException>(() => BrainCatalog.Create(new Settings())).Message);
}

/// <summary>These need the internet or an account, so they only run when asked for.</summary>
sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute(string variable)
    {
        if (Environment.GetEnvironmentVariable(variable) != "1") Skip = $"Opt in with {variable}=1";
    }
}

public class LiveTests
{
    [LiveFact("LIVE_SPEECH")]
    public async Task Voice_and_ears_understand_each_other()
    {
        await Pieces.Voice.Fetch(null, default); await Pieces.Ears.Fetch(null, default);
        using var sp = new Speech(); sp.LoadVoice("bella"); Assert.False(sp.Ready); sp.LoadEars(); Assert.True(sp.Ready);
        foreach (var v in Speech.Voices.Where(v => v.Pack.Ready() is not null))
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); var (a, rate) = sp.Say("Eltharion, where should I put my archers?", v.Id, 1); var said = w.Elapsed.TotalSeconds; w.Restart();
            var low = new float[(int)((long)a.Length * 16000 / rate)]; for (var i = 0; i < low.Length; i++) low[i] = a[(int)((long)i * rate / 16000)];
            var heard = sp.Hear(low); Console.WriteLine($"{v.Name}: speak {said:0.00}s for {(double)a.Length / rate:0.0}s, hear {w.Elapsed.TotalSeconds:0.00}s -> {heard}");
            Assert.Contains("should I put my", heard, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Equal("", sp.Hear(new float[16000 * 2]));
    }

    [LiveFact("LIVE_CHATGPT")]
    public async Task ChatGpt_answers()
    {
        await using var b = new CodexBrain("", false); Console.WriteLine("account: " + (await b.Account(default) is null ? "none" : "signed in")); Console.WriteLine(string.Join(", ", await b.Models(default)));
        await b.WarmUp(Personalities.Persona(new()), default);
        for (var i = 0; i < 2; i++)
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); double first = 0; var t = "";
            var jpg = Environment.GetEnvironmentVariable("LIVE_PICTURE") is { } f ? await File.ReadAllBytesAsync(f) : null;
            await foreach (var s in Sentences.Split(b.Ask(new(Personalities.Persona(new()), new GameMemory("Total War").Ask("What am I looking at?", jpg is not null), jpg), default))) { if (first == 0) first = w.Elapsed.TotalSeconds; t += "[" + s + "] "; }
            Console.WriteLine($"first sentence {first:0.0}s, all {w.Elapsed.TotalSeconds:0.0}s: {t}"); Assert.NotEqual("", t);
            await b.WarmUp(Personalities.Persona(new()), default);
        }
        // pressing the button again stops the old answer, and the next one still works
        var before = File.Exists(Paths.LogFile) ? File.ReadAllText(Paths.LogFile).Length : 0;
        using (var stop = new CancellationTokenSource()) { try { await foreach (var _ in b.Ask(new("Count slowly.", "Count from one to three hundred in words.", null), stop.Token)) stop.Cancel(); } catch (OperationCanceledException) { } }
        await Task.Delay(1500); var after = ""; await foreach (var x in b.Ask(new("Be brief.", "Say only the word ready.", null), default)) after += x;
        Console.WriteLine("after stopping: " + after); Assert.Contains("ready", after, StringComparison.OrdinalIgnoreCase); Assert.Equal(before, File.Exists(Paths.LogFile) ? File.ReadAllText(Paths.LogFile).Length : 0);
    }
}
