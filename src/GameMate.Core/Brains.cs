// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

namespace GameMate;

/// <summary>One question for the AI: who to be, what was said, and (usually) one picture of the game.</summary>
public sealed record Question(string Persona, string Text, byte[]? Jpeg);

/// <summary>A problem worth telling the player about, already in plain English.</summary>
public sealed class FriendlyException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Any AI. The rest of the app does not know or care which one is behind this.</summary>
public interface IBrain : IAsyncDisposable
{
    /// <summary>Gets ready ahead of time so the first question is not slow.</summary>
    Task WarmUp(string persona, CancellationToken stop);
    /// <summary>Streams the answer in small pieces, as it is written.</summary>
    IAsyncEnumerable<string> Ask(Question q, CancellationToken stop);
    /// <summary>The models this account can use.</summary>
    Task<IReadOnlyList<string>> Models(CancellationToken stop);
}

public enum SignIn { ChatGpt, Key, None, Custom }

/// <summary>One choice on the "Pick a brain" page.</summary>
public sealed record BrainChoice(string Id, string Name, SignIn SignIn, string Address, string KeyPage, string Explain, string DefaultModel = "");

public sealed record BrainConfig(string Brain, string Model, string LockedKey, string CustomAddress, bool FastLane, bool SendPicture)
{
    public string HistoryScope => Brain == "custom" ? "custom:" + CustomAddress : Brain;
}

public static class BrainCatalog
{
    public static readonly IReadOnlyList<BrainChoice> All =
    [
        new("chatgpt", "ChatGPT account", SignIn.ChatGpt, "", "",
            "Sign in with your normal ChatGPT account. No key needed. It uses the Codex allowance that comes with your plan."),
        new("claude", "Claude", SignIn.Key, "https://api.anthropic.com", "https://platform.claude.com/settings/keys",
            "Uses a Claude API key. Anthropic does not let other apps sign in with a Claude subscription, so make a key on their site and paste it here. Some plans (Max, Ultra, Team) include monthly API credits you can claim on claude.ai.",
            "claude-opus-5-5"),
        new("openai", "OpenAI API key", SignIn.Key, "https://api.openai.com/v1", "https://platform.openai.com/api-keys",
            "For people who pay OpenAI by use instead of a ChatGPT plan. Make a key, paste it here, then pick a model."),
        new("gemini", "Google Gemini", SignIn.Key, "https://generativelanguage.googleapis.com/v1beta/openai", "https://aistudio.google.com/apikey",
            "Make a key in Google AI Studio, paste it here, then pick a model."),
        new("grok", "Grok", SignIn.Key, "https://api.x.ai/v1", "https://console.x.ai",
            "Make a key on the xAI console, paste it here, then pick a model."),
        new("openrouter", "OpenRouter", SignIn.Key, "https://openrouter.ai/api/v1", "https://openrouter.ai/settings/keys",
            "One key, hundreds of models from nearly every company. Pick one that can see pictures."),
        new("ollama", "Ollama (free, on this PC)", SignIn.None, "http://localhost:11434/v1", "https://ollama.com/download",
            "Runs on your own graphics card. Free and private, but it shares the card with your game. Install Ollama, download a model that can see pictures, then pick it here."),
        new("lmstudio", "LM Studio (free, on this PC)", SignIn.None, "http://localhost:1234/v1", "https://lmstudio.ai",
            "Runs on your own graphics card. In LM Studio, load a model that can see pictures and turn on its local server, then pick it here."),
        new("custom", "Something else", SignIn.Custom, "", "",
            "Any AI service that speaks the OpenAI chat format. Paste its address (it usually ends in /v1) and a key if it needs one."),
    ];

    public static BrainChoice? Find(string id) => All.FirstOrDefault(b => b.Id == id);

    public static IBrain Create(Settings s) => Create(s.Connection());

    public static IBrain Create(BrainConfig s)
    {
        var c = Find(s.Brain) ?? throw new FriendlyException("Pick a brain for me first. Open my window and go to Brain.");
        var key = Settings.Unlock(s.LockedKey);
        var model = s.Model is { Length: > 0 } m ? m : c.DefaultModel;
        if (c.SignIn == SignIn.Key && key.Length == 0) throw new FriendlyException($"I need your {c.Name} key. Open my window and go to Brain.");
        return c.Id switch
        {
            "chatgpt" => new CodexBrain(model, s.FastLane),
            "claude" => new ClaudeBrain(key, model),
            "custom" => new OpenAiStyleBrain(c.Name, s.CustomAddress, key, model),
            _ => new OpenAiStyleBrain(c.Name, c.Address, key, model),
        };
    }
}
