// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameMate;

/// <summary>
/// What the mate knows about one game: a notes file the player can edit, and the last few things that were said.
/// Tip from the designer: good notes make a small, cheap AI feel like a smart one.
/// </summary>
public sealed partial class GameMemory
{
    const int Keep = 8;
    public sealed record Turn(DateTime When, string Asked, string Said);
    static readonly Lock Gate = new();
    static long generation;
    readonly long loadedAt;
    readonly List<Turn> turns = [];
    public string Game { get; }
    public string NotesFile { get; }
    readonly string memoryFile;

    [GeneratedRegex(@"[^\p{L}\p{Nd} ._-]+")] private static partial Regex Odd();
    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)$", RegexOptions.IgnoreCase)] private static partial Regex Reserved();

    static string Safe(string name)
    {
        var s = Odd().Replace(name, " ").Trim(' ', '.'); s = Regex.Replace(s, " {2,}", " ");
        if (s.Length > 60) s = s[..60].Trim();
        return s.Length == 0 ? "Unknown game" : Reserved().IsMatch(s) ? s + " game" : s;
    }

    public GameMemory(string game, string provider = "")
    {
        Game = Safe(game);
        NotesFile = Path.Combine(Paths.Notes, Game + ".txt");
        // Never forward old, unscoped transcripts. Notes are intentionally shared.
        var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(provider + "\n" + Game)));
        memoryFile = Path.Combine(Paths.Memory, "history-" + id + ".json");
        lock (Gate)
        {
            loadedAt = generation;
            try
            {
                if (File.Exists(memoryFile))
                    turns = (JsonSerializer.Deserialize<List<Turn>>(File.ReadAllText(memoryFile)) ?? [])
                        .Where(t => t is { Asked: not null, Said: not null }).TakeLast(Keep).ToList();
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { Log.Error("reading memory", e); }
        }
    }

    /// <summary>Makes the notes file if there is none yet, and returns its path.</summary>
    public string EnsureNotes()
    {
        if (!File.Exists(NotesFile)) File.WriteAllText(NotesFile, StarterNotes.For(Game));
        return NotesFile;
    }

    string Notes()
    {
        try
        {
            if (!File.Exists(NotesFile)) return StarterNotes.Known(Game) ?? "";
            var lines = File.ReadLines(NotesFile).Where(l => !l.TrimStart().StartsWith('#')).ToList();
            var t = string.Join('\n', lines).Trim(); return t.Length > 6000 ? t[..6000] : t;
        }
        catch (IOException) { return ""; }
    }

    /// <summary>Everything the AI gets to read along with the picture.</summary>
    public string Ask(string question, bool picture)
    {
        var b = new StringBuilder().Append("Game: ").AppendLine(Game);
        if (Notes() is { Length: > 0 } n) b.AppendLine().AppendLine("Notes from the player about this game:").AppendLine(n);
        List<Turn> recent;
        lock (Gate) recent = loadedAt == generation
            ? turns.Where(t => DateTime.UtcNow - t.When < TimeSpan.FromHours(12)).ToList() : [];
        if (recent.Count > 0)
        {
            b.AppendLine().AppendLine("Earlier in this session (do not repeat yourself):");
            foreach (var t in recent) b.AppendLine($"- Player: {(t.Asked.Length > 0 ? t.Asked : "(tapped the button)")} You: {t.Said}");
        }
        b.AppendLine();
        if (!picture) b.AppendLine("There is no picture this time.");
        b.Append(question.Length > 0 ? "The player says: " + question : "The player tapped the button. What do you make of this?");
        return b.ToString();
    }

    public void Learn(string asked, string said)
    {
        if (said.Length == 0) return;
        lock (Gate)
        {
            if (loadedAt != generation) return;
            turns.Add(new(DateTime.UtcNow, asked, said));
            if (turns.Count > Keep) turns.RemoveRange(0, turns.Count - Keep);
            try { File.WriteAllText(memoryFile, JsonSerializer.Serialize(turns)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("saving memory", e); }
        }
    }

    public static void ForgetAll()
    {
        lock (Gate)
        {
            generation++;
            foreach (var f in Directory.GetFiles(Paths.Memory, "*.json")) File.Delete(f);
        }
    }
}

/// <summary>Notes that come with the app. Anyone can add a game here.</summary>
public static class StarterNotes
{
    const string TotalWar = """
        - A strategy game in two halves: a turn-based campaign map, and real-time battles.
        - In battle, green bars are the player's units and red bars are the enemy. Unit cards run along the bottom of the screen.
        - Broad rule: spears beat cavalry; cavalry beats archers and artillery; archers need a line in front of them; charging the rear or flank breaks morale.
        """;

    public static string? Known(string game) =>
        game.Contains("Total War", StringComparison.OrdinalIgnoreCase) || game.Contains("Warhammer II", StringComparison.OrdinalIgnoreCase) || game.Contains("Warhammer2", StringComparison.OrdinalIgnoreCase) || game.Contains("Attila", StringComparison.OrdinalIgnoreCase) ? TotalWar : null;

    public static string For(string game) => $"""
        # Notes for {game}
        # Your game mate reads this file every time you press the button. Lines that start with # are ignored.
        # Write anything that helps: what the colors mean, house rules, your goal, words it keeps getting wrong.
        # Save the file and it is used right away.

        {Known(game) ?? "- What kind of game this is:\n- What I am trying to do:\n- What the colors and icons mean:"}
        """;
}
