// AI Game Mate. Idea and design by AI Empanada. Code written 100% by Claude.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace GameMate;

/// <summary>
/// A ChatGPT account, through OpenAI's own Codex app-server program. The player signs in on OpenAI's website; this app never sees the password.
/// It is locked down: it keeps its own folder, every tool is switched off, and anything it asks permission for is refused.
/// </summary>
public sealed class CodexBrain(string model, bool fast) : IBrain
{
    const string Quiet = """
        # Written by AI Game Mate. It only looks and talks, so every coding tool is off.
        web_search = "disabled"
        notify = []
        [features]
        plugins = false
        remote_plugin = false
        apps = false
        browser_use = false
        browser_use_external = false
        in_app_browser = false
        computer_use = false
        image_generation = false
        shell_tool = false
        unified_exec = false
        code_mode_host = false
        multi_agent = false
        goals = false
        hooks = false
        skill_mcp_dependency_install = false
        tool_suggest = false
        shell_snapshot = false
        sleep_tool = false
        workspace_dependencies = false
        view_image = false
        external_agent_memory_import = false
        """;

    Process? process; int counter; volatile string lastWords = "";
    readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode?>> waiting = new();
    readonly SemaphoreSlim starting = new(1, 1), writing = new(1, 1);
    volatile Channel<JsonObject> news = Channel.CreateUnbounded<JsonObject>();
    string? thread, threadPersona, chosen;

    async Task Start(CancellationToken stop)
    {
        if (process is { HasExited: false }) return;
        await starting.WaitAsync(stop);
        try
        {
            if (process is { HasExited: false }) return;
            var exe = Environment.GetEnvironmentVariable("AIGAMEMATE_CODEX") ?? Pieces.Codex.Ready() ?? throw new FriendlyException("The ChatGPT helper is not downloaded yet. Open my window and go to Brain.");
            await File.WriteAllTextAsync(Path.Combine(Paths.Codex, "config.toml"), Quiet, stop);
            var info = new ProcessStartInfo(exe)
            {
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
                WorkingDirectory = Paths.Empty, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            };
            info.Environment["CODEX_HOME"] = Paths.Codex;
            foreach (var k in new[] { "OPENAI_API_KEY", "CODEX_API_KEY" }) info.Environment.Remove(k);
            thread = null; news = Channel.CreateUnbounded<JsonObject>();
            var p = Process.Start(info) ?? throw new FriendlyException("The ChatGPT helper would not start.");
            p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) lastWords = e.Data; }; p.BeginErrorReadLine();
            process = p; _ = Task.Run(() => Read(p, news), CancellationToken.None);
            await Call("initialize", new JsonObject { ["clientInfo"] = new JsonObject { ["name"] = "ai_game_mate", ["title"] = Credits.App, ["version"] = "1.0.0" } }, stop);
            await Send(new JsonObject { ["method"] = "initialized" }, stop);
        }
        finally { starting.Release(); }
    }

    async Task Read(Process p, Channel<JsonObject> to)
    {
        try
        {
            while (await p.StandardOutput.ReadLineAsync() is { } line)
            {
                JsonObject? m; try { m = JsonNode.Parse(line) as JsonObject; } catch (JsonException) { continue; }
                if (m is null) continue;
                var asks = m["method"] is not null; var id = m["id"];
                if (id is not null && asks)                                   // it wants permission for something: the answer is always no
                    await Send(new JsonObject { ["id"] = id.DeepClone(), ["error"] = new JsonObject { ["code"] = -32000, ["message"] = "not allowed" } }, default);
                else if (id is not null && id.GetValueKind() == JsonValueKind.Number && waiting.TryRemove(id.GetValue<int>(), out var w))
                { if (m["error"] is { } e) w.TrySetException(new FriendlyException("ChatGPT had a problem: " + (e["message"]?.ToString() ?? "unknown"))); else w.TrySetResult(m["result"]?.DeepClone()); }
                else if (asks) to.Writer.TryWrite(m);
            }
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) { }
        to.Writer.TryComplete(); if (process == p) Log.Write("ChatGPT helper stopped: " + (lastWords.Length > 300 ? lastWords[..300] : lastWords));
        foreach (var k in waiting.Keys) if (waiting.TryRemove(k, out var w)) w.TrySetException(new FriendlyException("The ChatGPT helper stopped. Try again."));
    }

    async Task Send(JsonObject m, CancellationToken stop)
    {
        await writing.WaitAsync(stop);
        try { await process!.StandardInput.WriteLineAsync(m.ToJsonString()); await process.StandardInput.FlushAsync(CancellationToken.None); }
        catch (IOException e) { throw new FriendlyException("The ChatGPT helper stopped. Try again.", e); }
        finally { writing.Release(); }
    }

    async Task<JsonNode?> Call(string method, JsonObject parameters, CancellationToken stop)
    {
        var id = Interlocked.Increment(ref counter); var w = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously); waiting[id] = w;
        await Send(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters }, stop);
        try { return await w.Task.WaitAsync(TimeSpan.FromSeconds(40), stop); }
        catch (TimeoutException e) { throw new FriendlyException("ChatGPT took too long to answer.", e); }
        finally { waiting.TryRemove(id, out _); }
    }

    /// <summary>The signed-in account, or null.</summary>
    public async Task<string?> Account(CancellationToken stop)
    {
        await Start(stop);
        var a = (await Call("account/read", [], stop))?["account"];
        return a is null ? null : a["email"]?.ToString() ?? a["type"]?.ToString() ?? "signed in";
    }

    /// <summary>Opens OpenAI's sign-in page and waits until the player finishes there.</summary>
    public async Task SignIn(Action<string> openPage, CancellationToken stop)
    {
        await Start(stop);
        var r = await Call("account/login/start", new JsonObject { ["type"] = "chatgpt" }, stop);
        var url = r?["authUrl"]?.ToString(); var login = r?["loginId"]?.ToString();
        if (url is null || !url.StartsWith("https://auth.openai.com/")) throw new FriendlyException("ChatGPT did not give me a sign-in page. Try again.");
        openPage(url);
        try
        {
            await foreach (var m in news.Reader.ReadAllAsync(stop))
            {
                if (m["method"]?.ToString() != "account/login/completed" || (m["params"]?["loginId"]?.ToString() is { } l && l != login)) continue;
                if (m["params"]?["success"]?.GetValue<bool>() == true) return;
                throw new FriendlyException("The sign-in did not finish: " + (m["params"]?["error"]?.ToString() ?? "try again"));
            }
            throw new FriendlyException("The ChatGPT helper stopped. Try again.");
        }
        catch (OperationCanceledException) { if (login is not null) try { await Call("account/login/cancel", new JsonObject { ["loginId"] = login }, default); } catch (FriendlyException) { } throw; }
    }

    public async Task SignOut(CancellationToken stop) { await Start(stop); await Call("account/logout", [], stop); thread = null; }

    public async Task<IReadOnlyList<string>> Models(CancellationToken stop)
    {
        await Start(stop);
        var data = (await Call("model/list", [], stop))?["data"] as JsonArray ?? [];
        return [.. data.Where(m => m?["hidden"]?.GetValue<bool>() != true && SeesPictures(m))
            .Select(m => m?["model"]?.ToString() ?? "").Where(m => m.Length > 0)];
    }

    static bool SeesPictures(JsonNode? m) { var kinds = m?["inputModalities"] as JsonArray; return kinds is null || kinds.Any(x => x?.ToString() == "image"); }

    /// <summary>If the player has not picked a model: a quick mid-size one if there is one, otherwise the first.</summary>
    async Task<string> Pick(CancellationToken stop)
    {
        if (model.Length > 0) return model;
        if (chosen is not null) return chosen;
        var all = await Models(stop);
        return chosen = all.FirstOrDefault(m => m.EndsWith("-terra")) ?? all.FirstOrDefault() ?? throw new FriendlyException("This ChatGPT account has no models I can use.");
    }

    public async Task WarmUp(string persona, CancellationToken stop)
    {
        await Start(stop);
        if (thread is not null && threadPersona == persona) return;
        var p = new JsonObject
        {
            ["model"] = await Pick(stop), ["baseInstructions"] = persona, ["ephemeral"] = true, ["sandbox"] = "read-only", ["approvalPolicy"] = "never",
            ["cwd"] = Paths.Empty, ["config"] = new JsonObject { ["model_reasoning_effort"] = "low" },
        };
        if (fast) p["serviceTier"] = "fast";
        thread = (await Call("thread/start", p, stop))?["thread"]?["id"]?.ToString() ?? throw new FriendlyException("ChatGPT would not start a conversation. Are you signed in?");
        threadPersona = persona;
    }

    public async IAsyncEnumerable<string> Ask(Question q, [EnumeratorCancellation] CancellationToken stop)
    {
        await WarmUp(q.Persona, stop);
        var t = thread!; thread = null;
        while (news.Reader.TryRead(out _)) { }
        var input = new JsonArray(); string? file = null, turnId = null; var finished = false;
        try
        {
            if (q.Jpeg is not null)
            {
                file = Path.Combine(Paths.Temp, Guid.NewGuid().ToString("N") + ".jpg");
                await File.WriteAllBytesAsync(file, q.Jpeg, stop);
                input.Add(new JsonObject { ["type"] = "localImage", ["path"] = file });
            }
            input.Add(new JsonObject { ["type"] = "text", ["text"] = q.Text });
            turnId = (await Call("turn/start", new JsonObject { ["threadId"] = t, ["input"] = input }, stop))?["turn"]?["id"]?.ToString();
            await foreach (var m in news.Reader.ReadAllAsync(stop))
            {
                var p = m["params"]; var about = p?["threadId"]?.ToString();
                if (about is not null && about != t) continue;
                switch (m["method"]?.ToString())
                {
                    case "item/agentMessage/delta": if (p?["delta"]?.ToString() is { Length: > 0 } d) yield return d; break;
                    case "error":
                        var retrying = p?["willRetry"]?.GetValue<bool>() == true; var wrong = p?["error"]; var message = wrong?["message"]?.ToString();
                        if (!retrying) throw Explain(message);
                        break;
                    case "turn/completed":
                        finished = true;
                        var turn = p?["turn"]; var why = turn?["error"]?["message"]?.ToString();
                        if (turn?["status"]?.ToString() == "failed") throw Explain(why);
                        yield break;
                }
            }
            throw new FriendlyException("The ChatGPT helper stopped. Try again.");
        }
        finally
        {
            // the player pressed the button again: stop the old answer, so it does not use up the plan
            if (turnId is not null && !finished && process is { HasExited: false }) _ = Stop(t, turnId);
            if (file is not null) try { File.Delete(file); } catch (IOException) { }
        }
    }

    async Task Stop(string t, string turn)
    {
        try { await Call("turn/interrupt", new JsonObject { ["threadId"] = t, ["turnId"] = turn }, default); }
        catch (Exception e) when (e is FriendlyException or ObjectDisposedException or NullReferenceException) { Log.Write("could not stop the old answer: " + e.Message); }
    }

    static FriendlyException Explain(string? said) => new(said is null ? "ChatGPT had a problem. Try again."
        : said.Contains("limit", StringComparison.OrdinalIgnoreCase) ? "Your ChatGPT plan has hit its limit for now. " + said
        : said.Contains("401") || said.Contains("auth", StringComparison.OrdinalIgnoreCase) ? "ChatGPT needs you to sign in again. Open my window and go to Brain."
        : "ChatGPT had a problem: " + (said.Length > 200 ? said[..200] : said));

    public async ValueTask DisposeAsync()
    {
        var p = process; process = null;
        if (p is null) return;
        try { if (!p.HasExited) { p.Kill(true); await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)); } }
        catch (Exception e) when (e is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception) { }
        p.Dispose();
    }
}
