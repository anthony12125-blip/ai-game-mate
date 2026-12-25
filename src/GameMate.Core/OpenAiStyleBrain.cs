// AI Game Mate. Idea and design by AI Empanada. Code written 100% by Claude.

using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace GameMate;

/// <summary>Talks to anything that uses the OpenAI chat format: OpenAI, Gemini, Grok, OpenRouter, Ollama, LM Studio and many more.</summary>
public sealed class OpenAiStyleBrain : IBrain
{
    readonly HttpClient http; readonly string name, address, model;

    public OpenAiStyleBrain(string name, string address, string key, string model, HttpMessageHandler? handler = null)
    {
        address = address.Trim().TrimEnd('/');
        if (!Uri.TryCreate(address, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http"))
            throw new FriendlyException("That address does not look right. It should start with https:// and usually ends in /v1.");
        if (key.Length > 0 && u.Scheme == "http" && !u.IsLoopback)
            throw new FriendlyException("That address starts with http, not https, so your key could be seen by others. Use the https address.");
        (this.name, this.address, this.model) = (name, address, model);
        http = new HttpClient(handler ?? new SocketsHttpHandler { PooledConnectionIdleTimeout = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(90) };
        if (key.Length > 0) http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
    }

    public Task WarmUp(string persona, CancellationToken stop) => Task.CompletedTask;

    public async IAsyncEnumerable<string> Ask(Question q, [EnumeratorCancellation] CancellationToken stop)
    {
        if (model.Length == 0) throw new FriendlyException("Pick a model for me first. Open my window and go to Brain.");
        object content = q.Jpeg is null ? q.Text : new object[]
        {
            new { type = "image_url", image_url = new { url = "data:image/jpeg;base64," + Convert.ToBase64String(q.Jpeg) } },
            new { type = "text", text = q.Text },
        };
        var body = JsonSerializer.Serialize(new
        {
            model, stream = true,
            messages = new object[] { new { role = "system", content = q.Persona }, new { role = "user", content } },
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, address + "/chat/completions") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        using var res = await Send(req, stop);
        using var reader = new StreamReader(await res.Content.ReadAsStreamAsync(stop));
        while (await reader.ReadLineAsync(stop) is { } line)
        {
            if (!line.StartsWith("data:")) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") yield break;
            if (Piece(data) is { Length: > 0 } piece) yield return piece;
        }
    }

    static string? Piece(string data)
    {
        if (data.Length == 0) return null;
        using var d = JsonDocument.Parse(data);
        if (d.RootElement.TryGetProperty("error", out var err)) throw new FriendlyException("The AI service had a problem: " + Trim(err.ToString()));
        return d.RootElement.TryGetProperty("choices", out var c) && c.ValueKind == JsonValueKind.Array && c.GetArrayLength() > 0
            && c[0].TryGetProperty("delta", out var delta) && delta.TryGetProperty("content", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
    }

    public async Task<IReadOnlyList<string>> Models(CancellationToken stop)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, address + "/models");
        using var res = await Send(req, stop);
        using var d = JsonDocument.Parse(await res.Content.ReadAsStringAsync(stop));
        if (!d.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return [];
        return [.. data.EnumerateArray().Select(m => m.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "").Where(m => m.Length > 0).Order()];
    }

    async Task<HttpResponseMessage> Send(HttpRequestMessage req, CancellationToken stop)
    {
        HttpResponseMessage res;
        try { res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, stop); }
        catch (HttpRequestException e)
        {
            throw new FriendlyException(new Uri(address).IsLoopback ? $"I can't reach {name}. Is it running on this PC?" : $"I can't reach {name}. Check your internet connection.", e);
        }
        catch (OperationCanceledException e) when (!stop.IsCancellationRequested) { throw new FriendlyException($"{name} took too long to answer.", e); }
        if (res.IsSuccessStatusCode) return res;
        var said = Trim(await res.Content.ReadAsStringAsync(stop)); var code = res.StatusCode; res.Dispose();
        throw new FriendlyException(code switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => $"{name} did not accept the key. Check it on the Brain page.",
            HttpStatusCode.PaymentRequired => $"Your {name} account is out of credit.",
            HttpStatusCode.NotFound => $"{name} does not know the model \"{model}\". Pick another one on the Brain page.",
            HttpStatusCode.TooManyRequests => $"{name} says you have hit a limit. Wait a bit, or check your credit.",
            HttpStatusCode.BadRequest => $"{name} could not use that request. The model may not be able to see pictures. It said: {said}",
            _ => $"{name} had a problem ({(int)code}). It said: {said}",
        });
    }

    static string Trim(string s) => s.Length <= 200 ? s : s[..200] + "...";
    public ValueTask DisposeAsync() { http.Dispose(); return ValueTask.CompletedTask; }
}
