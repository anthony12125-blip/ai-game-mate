// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Text.RegularExpressions;

namespace GameMate;

/// <summary>Works out what a game is called from its program file. Never uses the window title, which can hold private text.</summary>
public static partial class GameName
{
    [GeneratedRegex(@"[\\/](?:steamapps[\\/]common|Epic Games|GOG Games|GOG Galaxy[\\/]Games|XboxGames)[\\/]([^\\/]+)[\\/]", RegexOptions.IgnoreCase)] private static partial Regex StoreFolder();
    [GeneratedRegex(@"[-_ ]?(?:Win64|Win32|WinGDK|x64|x86)?[-_ ]?Shipping$|[-_ ](?:Win64|Win32|WinGDK|x64|x86|dx11|dx12|vulkan)$", RegexOptions.IgnoreCase)] private static partial Regex Ending();
    [GeneratedRegex(@"unreal|bootstrappackagedgame|unity ?player|^unity$|godot|electron|java|openjdk|gamemaker|microsoft|^application$|^game$|^launcher$", RegexOptions.IgnoreCase)] private static partial Regex Engine();

    public static string Pick(string path, string? product, string? description, string process)
    {
        if (StoreFolder().Match(path) is { Success: true } m) return m.Groups[1].Value;      // the store's own name for the game
        foreach (var s in new[] { product, description })
            if (Ending().Replace(s?.Trim() ?? "", "") is { Length: > 1 } t && !Engine().IsMatch(t)) return t;
        if (process.StartsWith("java", StringComparison.OrdinalIgnoreCase)) return "Java game";
        return Ending().Replace(process, "") is { Length: > 1 } p ? p : process;
    }
}
