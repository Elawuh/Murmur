using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;

namespace Murmur.UI;

// Dragging in the list on the left: into another order, and buttons also into a folder or out of it.
public sealed partial class ActionsWindow
{
    private BarButton? moving;

    // Where letting go puts it: into a folder, or before a place in one or on the bar.
    private (BarButton? Folder, int At)? target;

    private void Drag(BarButton b, List<BarButton> of, Vector2 at)
    {
        var size = new Vector2(ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - at.X, UI.Draw.Px(40));
        if (moving is null && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            moving = b;
        if (moving is null || moving == b)
            return;
        var y = ImGui.GetMousePos().Y - at.Y;
        if (y < 0 || y >= size.Y + UI.Draw.Px(2) || !BarButtons.Fits(moving, BarButtons.FolderOf(Bar, b)))
            return;
        var (t, folder) = (plugin.Theme, BarButtons.FolderOf(Bar, b));
        // The middle of a folder is the folder, its edges are the places next to it.
        if (b.Folder && y > size.Y * 0.2f && y < size.Y * 0.8f)
        {
            if (!BarButtons.Fits(moving, b))
                return;
            target = (b, b.Items.Count);
            UI.Draw.List.AddRectFilled(at, at + size, Theme.Alpha(t.Accent, 0.16f), UI.Draw.Px(10));
            UI.Draw.List.AddRect(at, at + size, t.Accent, UI.Draw.Px(10));
            return;
        }

        var after = y >= size.Y / 2;
        target = (folder, of.IndexOf(b) + (after ? 1 : 0));
        Line(at, after ? size.Y : 0);
    }

    private CustomCommand? shifting,
        shiftTo;
    private bool shiftAfter;

    private void Shift(CustomCommand c, Vector2 at)
    {
        if (shifting is null && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            shifting = c;
        var tall = UI.Draw.Px(40);
        var y = ImGui.GetMousePos().Y - at.Y;
        if (shifting is null || shifting == c || y < 0 || y >= tall + UI.Draw.Px(2))
            return;
        (shiftTo, shiftAfter) = (c, y >= tall / 2);
        Line(at, shiftAfter ? tall : 0);
    }

    private void Shifted()
    {
        if (shifting is not { } c)
            return;
        ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNs);
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            // Actions and macros are in the same list, which is why it goes by the one next to it.
            if (shiftTo is { } next && All.Remove(c))
            {
                All.Insert(All.IndexOf(next) + (shiftAfter ? 1 : 0), c);
                plugin.SaveQuietly();
            }

            shifting = null;
        }

        shiftTo = null;
    }

    private void Line(Vector2 at, float down)
    {
        var (y, right) = (at.Y + down, ImGui.GetWindowPos().X + ImGui.GetWindowWidth());
        UI.Draw.List.AddRectFilled(new Vector2(at.X, y - UI.Draw.Px(1)), new Vector2(right, y + UI.Draw.Px(1)), plugin.Theme.Accent);
    }

    private void Dropped()
    {
        if (moving is not { } b)
            return;
        // Below all of them is the end of the bar.
        if (
            target is null
            && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)
            && ImGui.GetMousePos().Y > ImGui.GetCursorScreenPos().Y
        )
            target = (null, Bar.Count);
        ImGui.SetMouseCursor(target is null ? ImGuiMouseCursor.NotAllowed : ImGuiMouseCursor.Hand);
        UI.Draw.Tip(plugin.Buttons.Title(b));
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (target is { } to)
            {
                BarButtons.Place(Bar, b, to.Folder, to.At);
                plugin.SaveQuietly();
            }

            (button, moving) = (BarButtons.All(Bar).Contains(b) ? b : Bar.FirstOrDefault(), null);
        }

        target = null;
    }
}
