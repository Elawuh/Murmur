using System.Runtime.InteropServices;

namespace Murmur.Game;

// Whether the player is in another program. A chat window dragged out of the game still counts as the game.
public sealed class Absence
{
    public Func<bool> InFront = ReadInFront;

    public bool Away { get; private set; }

    // Goes up each time they leave.
    public int Times { get; private set; }

    public void Update()
    {
        var now = !InFront();
        if (now && !Away)
            Times++;
        Away = now;
    }

    private static bool ReadInFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        return id == Environment.ProcessId;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);
}
