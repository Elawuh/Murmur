using System.Runtime.InteropServices;

namespace Murmur.Game;

// Whether the player is in another program. A chat window dragged out of the game still counts as the game.
public sealed class Absence
{
    public Func<bool> InFront = ReadInFront;

    public bool Away { get; private set; }

    // Goes up each time they leave.
    public int Times { get; private set; }

    private DateTime left;

    public Func<DateTime> LastInput = ReadLastInput;

    // When the player last did something, as far as the game could see it.
    public DateTime Seen() => Away && left < LastInput() ? left : LastInput();

    public void Update()
    {
        var now = !InFront();
        if (now && !Away)
            (Times, left) = (Times + 1, DateTime.Now);
        Away = now;
    }

    private static bool ReadInFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        return id == Environment.ProcessId;
    }

    private static DateTime ReadLastInput()
    {
        var last = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref last)
            ? DateTime.Now.AddMilliseconds(-(double)unchecked((uint)Environment.TickCount - last.Time))
            : DateTime.Now;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size,
            Time;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);
}
