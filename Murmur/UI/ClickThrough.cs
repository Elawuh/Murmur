using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Murmur.UI;

// Lets the mouse through a window to the game, apart from the button that switches it off again.
public static class ClickThrough
{
    // After the window has been drawn: this counts until it is drawn the next time.
    public static unsafe void Apply(string window, Vector2 button, float side)
    {
        var g = ImGui.GetCurrentContext();
        // Turning the camera across the button isn't a click on it.
        if (Over(button, new Vector2(side)) && (!Held || g.ActiveId != 0))
            return;
        var root = ImGuiP.FindWindowByName(window);
        if (root.IsNull)
            return;
        for (var i = 0; i < g.Windows.Size; i++)
            if (g.Windows[i].RootWindow == root.Handle)
                g.Windows[i].Flags |= ImGuiWindowFlags.NoMouseInputs;
    }

    // Looked at, rather than passed by while turning the camera.
    public static bool Hovers(Vector2 at, Vector2 size) => !Held && Over(at, size);

    private static bool Held =>
        ImGui.IsMouseDown(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right) || ImGui.IsMouseDown(ImGuiMouseButton.Middle);

    private static bool Over(Vector2 at, Vector2 size)
    {
        var mouse = ImGui.GetMousePos();
        return mouse.X >= at.X && mouse.Y >= at.Y && mouse.X < at.X + size.X && mouse.Y < at.Y + size.Y;
    }
}
