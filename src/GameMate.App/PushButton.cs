// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

namespace GameMate.App;

/// <summary>
/// Watches one key, mouse button or controller button. It only looks at whether the button is down; it does not block it or hook into anything,
/// so the game still gets the button too. That is why the default is F8, which few games use.
/// </summary>
sealed class PushButton : IDisposable
{
    public const int PadBase = 0x10000;
    readonly Thread thread; volatile bool stop, learning; volatile int code;
    public event Action? Down; public event Action? Up; public event Action<int>? Learned;
    public int Code { get => code; set => code = value; }

    public PushButton(int code) { this.code = code; thread = new Thread(Watch) { IsBackground = true, Name = "push button", Priority = ThreadPriority.AboveNormal }; thread.Start(); }

    /// <summary>The next button pressed becomes the talk button.</summary>
    public void Learn() => learning = true;
    public void StopLearning() => learning = false;

    static bool IsDown(int c) => c >= PadBase ? (Native.PadButtons() & (c - PadBase)) != 0 : (Native.GetAsyncKeyState(c) & 0x8000) != 0;

    static int? AnyDown()
    {
        for (var c = 4; c < 0xFF; c++) if (c is not (0x07 or 0x10 or 0x11 or 0x12 or 0x5B or 0x5C) && IsDown(c)) return c;   // not the generic Shift/Ctrl/Alt or Windows keys
        var p = Native.PadButtons(); return p == 0 ? null : PadBase + (p & -p);
    }

    void Watch()
    {
        var was = false;
        while (!stop)
        {
            if (learning)
            {
                while (!stop && learning && AnyDown() is not null) Thread.Sleep(15);             // wait until everything is let go
                int? got = null; while (!stop && learning && (got = AnyDown()) is null) Thread.Sleep(15);
                if (got is { } g && learning) { learning = false; if (g != 0x1B) code = g; Learned?.Invoke(code); while (!stop && AnyDown() is not null) Thread.Sleep(15); }
                was = false; continue;
            }
            var now = IsDown(code);
            if (now != was) { was = now; try { (now ? Down : Up)?.Invoke(); } catch (Exception e) { Log.Error("button", e); } }
            Thread.Sleep(12);
        }
    }

    public void Dispose()
    {
        stop = true;
        learning = false;
        if (Thread.CurrentThread != thread) thread.Join(TimeSpan.FromSeconds(1));
    }
}
