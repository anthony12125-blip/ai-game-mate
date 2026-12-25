// No Windows libraries, screen access or live microphone are used by the engine tests.
namespace GameMate.App;

static class Native
{
    public static volatile int Key;
    public static ushort PadButtons() => 0;
    public static short GetAsyncKeyState(int key) => key == Key ? short.MinValue : (short)0;
}

sealed class Mic
{
    public volatile bool Opened;
    public int Opens;
    public void Open(int device) { Opens++; Opened = true; }
    public float[] Close() { Opened = false; return []; }
}

sealed record Look(string Game, byte[]? Jpeg, bool Black);

static class ScreenGrabber
{
    public static int Shots;
    public static Look Take(bool picture, nint window)
    {
        if (picture) Interlocked.Increment(ref Shots);
        return new("Test game", picture ? [1, 2, 3] : null, false);
    }
}

sealed class Speaker
{
    public Task Play(float[] samples, int rate, double volume, CancellationToken stop)
        => throw new FriendlyException("No speakers");
}
