// AI Game Mate. Idea and design by AI Empanada. Original code by Claude. Bug fixes, testing and build guide by ChatGPT (OpenAI Codex).

using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace GameMate.App;

/// <summary>The few Windows calls the app needs. No hooks, no injection, nothing that touches a game's memory.</summary>
static partial class Native
{
    [LibraryImport("user32.dll")] public static partial short GetAsyncKeyState(int key);
    [LibraryImport("user32.dll")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] public static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static partial nint GetLong(nint w, int i);
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static partial nint SetLong(nint w, int i, nint v);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowPos(nint w, nint after, int x, int y, int cx, int cy, uint flags);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetWindowDisplayAffinity(nint w, uint affinity);
    [LibraryImport("user32.dll")] private static partial uint MapVirtualKeyW(uint code, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetKeyNameTextW(int l, StringBuilder s, int max);

    [LibraryImport("user32.dll")] private static partial void keybd_event(byte key, byte scan, uint flags, nuint extra);
    /// <summary>Only for the self-test: presses the talk button. The app never presses anything while you play.</summary>
    public static void PressForTest(int key, bool down) => keybd_event((byte)key, 0, down ? 0u : 2u, 0);

    [StructLayout(LayoutKind.Sequential)] struct Pad { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [DllImport("xinput1_4.dll")] private static extern uint XInputGetState(uint index, out Pad p);
    static bool noPad; static DateTime nextPadLook;

    /// <summary>Which controller buttons are down. Looks for a missing controller only now and then, because that check is slow.</summary>
    public static ushort PadButtons()
    {
        if (noPad || DateTime.UtcNow < nextPadLook) return 0;
        try { if (XInputGetState(0, out var p) == 0) return p.Buttons; nextPadLook = DateTime.UtcNow.AddSeconds(3); }
        catch (DllNotFoundException) { noPad = true; }
        catch (EntryPointNotFoundException) { noPad = true; }
        return 0;
    }

    /// <summary>Lets clicks go straight through to the game, never takes focus, and stays out of Alt+Tab.</summary>
    public static void Ghost(Window w, bool clicksPassThrough)
    {
        const int ExStyle = -20; const long Transparent = 0x20, Tool = 0x80, NoActivate = 0x08000000;
        var h = new WindowInteropHelper(w).Handle; var s = (long)GetLong(h, ExStyle) | Tool | NoActivate;
        SetLong(h, ExStyle, (nint)(clicksPassThrough ? s | Transparent : s & ~Transparent));
    }

    public static void KeepOnTop(Window w) => SetWindowPos(new WindowInteropHelper(w).Handle, -1, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
    /// <summary>Leaves a window out of screen pictures, so the mate does not see itself.</summary>
    public static void HideFromPictures(nint w, bool hide) => SetWindowDisplayAffinity(w, hide ? 0x11u : 0u);

    [LibraryImport("kernel32.dll")] private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool QueryFullProcessImageNameW(nint process, uint flags, StringBuilder path, ref uint size);

    /// <summary>Where a program's file is, using the most limited permission Windows has. "" if Windows says no.</summary>
    public static string ProgramFile(uint id)
    {
        var h = OpenProcess(0x1000, false, id); if (h == 0) return "";
        try { var s = new StringBuilder(1024); var n = (uint)s.Capacity; return QueryFullProcessImageNameW(h, 0, s, ref n) ? s.ToString() : ""; }
        finally { CloseHandle(h); }
    }

    public static string KeyName(int code)
    {
        if (code >= PushButton.PadBase) return "Controller " + (code - PushButton.PadBase) switch
        {
            0x0001 => "Up", 0x0002 => "Down", 0x0004 => "Left", 0x0008 => "Right", 0x0010 => "Start", 0x0020 => "Back", 0x0040 => "left stick click", 0x0080 => "right stick click",
            0x0100 => "LB", 0x0200 => "RB", 0x1000 => "A", 0x2000 => "B", 0x4000 => "X", 0x8000 => "Y", _ => "button",
        };
        switch (code) { case 4: return "Middle mouse button"; case 5: return "Side mouse button 1"; case 6: return "Side mouse button 2"; case >= 0x70 and <= 0x87: return "F" + (code - 0x6F); }
        var scan = MapVirtualKeyW((uint)code, 0); var extended = code is >= 0x21 and <= 0x2E or 0x6F or 0x90 or 0xA3 or 0xA5;
        var s = new StringBuilder(64); return GetKeyNameTextW((int)(scan << 16) | (extended ? 1 << 24 : 0), s, s.Capacity) > 0 ? s.ToString() : $"Key {code}";
    }
}
