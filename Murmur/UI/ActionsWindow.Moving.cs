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

        // The last one's lower edge is the place after the folder it is in.
        if (folder is not null && b == of[^1] && (b.Closed || b.Items.Count == 0) && y > size.Y * 0.75f)
        {
            After(folder);
            Line(at - new Vector2(UI.Draw.Px(14), 0), size.Y);
            return;
        }

        var after = y >= size.Y / 2;
        target = (folder, of.IndexOf(b) + (after ? 1 : 0));
        Line(at, after ? size.Y : 0);
    }

    private void After(BarButton folder)
    {
        var above = BarButtons.FolderOf(Bar, folder);
        target = (above, (above?.Items ?? Bar).IndexOf(folder) + 1);
    }

    // Where the buttons below the list are, which is the way out of a folder while something from one is held.
    private (Vector2 From, Vector2 To) way;

    private string? From =>
        moving is { } b && BarButtons.FolderOf(Bar, b) is { } f ? plugin.Buttons.Title(f)
        : shifting is { } c && Of(c) is { } g ? Title(g)
        : null;

    private bool OnWay => From is not null && ImGui.IsMouseHoveringRect(way.From, way.To, false);

    private bool WayOut()
    {
        if (From is not { } from)
            return false;
        var (t, on) = (plugin.Theme, OnWay);
        UI.Draw.List.AddRectFilled(way.From, way.To, Theme.Alpha(t.Accent, on ? 0.3f : 0.12f), UI.Draw.Px(10));
        UI.Draw.List.AddRect(way.From, way.To, Theme.Alpha(t.Accent, on ? 1 : 0.5f), UI.Draw.Px(10));
        var size = way.To - way.From;
        UI.Draw.Centred(way.From, size, t.Ink, UI.Draw.Fit("Take out of " + from, size.X - UI.Draw.Px(12)));
        return true;
    }

    private CustomCommand? shifting;
    private ActionFolder? lifted;

    // Where letting go puts an action: into a folder or none, and next to which one.
    private (ActionFolder? Folder, CustomCommand? Next, bool After)? shiftTo;
    private (ActionFolder Next, bool After)? liftTo;

    private void Shift(CustomCommand c, Vector2 at)
    {
        if (shifting is null && lifted is null && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            shifting = c;
        var tall = UI.Draw.Px(40);
        var y = ImGui.GetMousePos().Y - at.Y;
        if (shifting is null || shifting == c || y < 0 || y >= tall + UI.Draw.Px(2))
            return;
        var after = y >= tall / 2;
        shiftTo = (Of(c), c, after);
        Line(at, after ? tall : 0);
    }

    private void Shift(ActionFolder f, Vector2 at)
    {
        if (shifting is null && lifted is null && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            lifted = f;
        var size = new Vector2(ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - at.X, UI.Draw.Px(40));
        var y = ImGui.GetMousePos().Y - at.Y;
        if (y < 0 || y >= size.Y + UI.Draw.Px(2))
            return;
        if (shifting is not null)
        {
            shiftTo = (f, null, true);
            UI.Draw.List.AddRectFilled(at, at + size, Theme.Alpha(plugin.Theme.Accent, 0.16f), UI.Draw.Px(10));
            UI.Draw.List.AddRect(at, at + size, plugin.Theme.Accent, UI.Draw.Px(10));
        }
        else if (lifted is not null && lifted != f)
        {
            liftTo = (f, y >= size.Y / 2);
            Line(at, y >= size.Y / 2 ? size.Y : 0);
        }
    }

    private void Shifted()
    {
        if (shifting is null && lifted is null)
            return;
        if (!OnWay)
            Along();
        UI.Draw.Tip(shifting is not null ? shifting.Title : Title(lifted!));
        if (shifting is not null && (OnWay || (shiftTo is null && Below())))
            shiftTo = (null, null, true);
        ImGui.SetMouseCursor(shiftTo is null && liftTo is null ? ImGuiMouseCursor.NotAllowed : ImGuiMouseCursor.Hand);
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (shifting is { } c && shiftTo is { } to)
                ActionFolders.Put(All, c, to.Folder, to.Next, to.After);
            if (lifted is { } f && liftTo is { } place)
                ActionFolders.Place(AllFolders, f, place.Next, place.After);
            if (shiftTo is not null || liftTo is not null)
                plugin.SaveQuietly();
            (shifting, lifted) = (null, null);
        }

        (shiftTo, liftTo) = (null, null);
    }

    // A long list goes along near its ends.
    private static void Along()
    {
        var (y, top, edge) = (ImGui.GetMousePos().Y, ImGui.GetWindowPos().Y, UI.Draw.Px(18));
        var by =
            y < top + edge ? -1
            : y > top + ImGui.GetWindowHeight() - edge ? 1
            : 0;
        if (by != 0 && ImGui.GetScrollMaxY() > 0)
            ImGui.SetScrollY(Math.Clamp(ImGui.GetScrollY() + (by * UI.Draw.Px(300) * ImGui.GetIO().DeltaTime), 0, ImGui.GetScrollMaxY()));
    }

    // The empty rest of the list.
    private static bool Below() =>
        ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && ImGui.GetMousePos().Y > ImGui.GetCursorScreenPos().Y;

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
        if (!OnWay)
            Along();
        if (OnWay)
            After(BarButtons.FolderOf(Bar, b)!);
        else if (target is null && Below())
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
