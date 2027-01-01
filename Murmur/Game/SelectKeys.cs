using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;

namespace Murmur.Game;

// Keys for highlighted text. The game has the keyboard unless something is being typed, and would act on them as well.
public static class SelectKeys
{
    private static readonly (VirtualKey Key, bool Ctrl)[] All = [(VirtualKey.C, true), (VirtualKey.A, true), (VirtualKey.ESCAPE, false)];

    private static readonly HashSet<VirtualKey> held = [];
    private static VirtualKey? pressed;
    private static int wantedFrame = -10;

    public static Func<VirtualKey, bool> StillDown = key => (GetAsyncKeyState((int)key) & 0x8000) != 0;

    // For each frame that text is highlighted in a chat with the focus.
    public static void Want() => wantedFrame = ImGui.GetFrameCount();

    public static VirtualKey? Take()
    {
        var key = pressed;
        pressed = null;
        return key;
    }

    public static void Update()
    {
        var wanted = ImGui.GetFrameCount() - wantedFrame <= 2;
        if (!wanted)
            pressed = null;
        if (!wanted && held.Count == 0)
            return;
        var ctrl = Svc.Keys[VirtualKey.CONTROL];
        foreach (var (key, withCtrl) in All)
        {
            if (!Svc.Keys[key])
            {
                // A key that was held back looks let go here, until it repeats.
                if (held.Contains(key) && !StillDown(key))
                    held.Remove(key);
                continue;
            }

            if (!held.Contains(key))
            {
                if (!wanted || ctrl != withCtrl)
                    continue;
                held.Add(key);
                pressed = key;
            }

            Svc.Keys[key] = false;
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern short GetAsyncKeyState(int key);
}
