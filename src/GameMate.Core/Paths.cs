// AI Game Mate. Idea and design by AI Empanada. Code written 100% by Claude.

namespace GameMate;

/// <summary>Where things live. Everything the app keeps is in two folders, so removing it is easy.</summary>
public static class Paths
{
    static string Make(params string[] parts) { var p = Path.Combine(parts); Directory.CreateDirectory(p); return p; }

    /// <summary>Settings, voices and sign-in. Set AIGAMEMATE_HOME to put them somewhere else.</summary>
    public static string Home => Make(Environment.GetEnvironmentVariable("AIGAMEMATE_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI Game Mate"));

    public static string Pieces => Make(Home, "pieces");
    public static string Memory => Make(Home, "memory");
    public static string Codex => Make(Home, "chatgpt");
    public static string Empty => Make(Home, "empty");
    public static string Temp => Make(Home, "temp");
    public static string SettingsFile => Path.Combine(Home, "settings.json");
    public static string LogFile => Path.Combine(Home, "log.txt");

    /// <summary>Game notes sit in Documents, because people are meant to open and edit them.</summary>
    public static string Notes => Make(Environment.GetEnvironmentVariable("AIGAMEMATE_HOME") is { } h ? Path.Combine(h, "notes")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AI Game Mate Notes"));
}

/// <summary>A small text log for troubleshooting. It never contains keys, pictures or what was said.</summary>
public static class Log
{
    static readonly Lock Gate = new();
    public static void Write(string what)
    {
        try
        {
            lock (Gate)
            {
                var f = new FileInfo(Paths.LogFile);
                if (f.Exists && f.Length > 1_000_000) f.Delete();
                File.AppendAllText(Paths.LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {what}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
