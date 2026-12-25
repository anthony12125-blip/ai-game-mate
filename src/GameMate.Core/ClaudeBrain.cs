// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Runtime.CompilerServices;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

namespace GameMate;

/// <summary>Claude, through Anthropic's official C# library and the player's own API key.</summary>
public sealed class ClaudeBrain(string key, string model, string address = "https://api.anthropic.com") : IBrain
{
    readonly AnthropicClient client = new() { ApiKey = key, BaseUrl = address, Timeout = TimeSpan.FromSeconds(90) };

    public Task WarmUp(string persona, CancellationToken stop) => Task.CompletedTask;

    public async IAsyncEnumerable<string> Ask(Question q, [EnumeratorCancellation] CancellationToken stop)
    {
        List<BetaContentBlockParam> content = [];
        if (q.Jpeg is not null)
            content.Add(new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(q.Jpeg), MediaType = MediaType.ImageJpeg } });
        content.Add(new BetaTextBlockParam { Text = q.Text });

        // Older models do not take an effort level or a fallback, so those are only sent to models known to accept them.
        var modern = model is "claude-opus-5-5" or "claude-opus-5" or "claude-sonnet-5-5" or "claude-fable-5-2" or "claude-fable-5-1";
        var request = new MessageCreateParams
        {
            Model = model, MaxTokens = 4000, System = q.Persona,
            Messages = [new BetaUserMessageParam { Content = content }],
        };
        if (modern) request = request with
        {
            OutputConfig = new BetaOutputConfig { Effort = Effort.Low },      // quick answers matter more than deep thought here
            Betas = ["server-side-fallback-2026-07-01"], Fallbacks = new Default(),
        };

        await using var events = client.Beta.Messages.CreateStreaming(request, stop).GetAsyncEnumerator(stop);
        while (true)
        {
            try { if (!await events.MoveNextAsync()) yield break; }
            catch (Exception e) when (e is not OperationCanceledException) { throw Explain(e); }
            if (events.Current.TryPickContentBlockDelta(out var d) && d.Delta.TryPickText(out var t)) yield return t.Text;
            else if (events.Current.TryPickDelta(out var end) && end.Delta.StopReason?.Raw() == "refusal")
                throw new FriendlyException("Claude declined to answer that one. Try asking another way.");
        }
    }

    public async Task<IReadOnlyList<string>> Models(CancellationToken stop)
    {
        try { return [.. (await client.Models.List(cancellationToken: stop)).Items.Select(m => m.ID)]; }
        catch (Exception e) when (e is not OperationCanceledException) { throw Explain(e); }
    }

    FriendlyException Explain(Exception e) => e switch
    {
        AnthropicUnauthorizedException or AnthropicForbiddenException => new("Claude did not accept the key. Check it on the Brain page.", e),
        AnthropicNotFoundException => new($"Claude does not know the model \"{model}\". Pick another one on the Brain page.", e),
        AnthropicRateLimitException => new("Claude says you have hit a limit. Wait a bit and try again.", e),
        Anthropic5xxException => new("Claude is having trouble right now. Try again in a moment.", e),
        AnthropicApiException => new(e.Message.Contains("credit") ? "Your Claude API account is out of credit." : "Claude could not use that request. Check the model and try again.", e),
        _ => new("I can't reach Claude. Check your internet connection.", e),
    };

    public ValueTask DisposeAsync() { client.Dispose(); return ValueTask.CompletedTask; }
}
