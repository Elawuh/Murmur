using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Murmur.UI;

public sealed partial class StreamView
{
    // How far down the line is, from the last frame.
    private float? newAt;
    private double newInView;
    private bool newSeen,
        onLeftOff,
        onDismiss;

    private int jumpsAt;
    private (Vector2 At, Vector2 Size)? jumpUp,
        jumpDown;

    // The mouse is on one of the buttons to jump with. They work in a window that lets clicks through too.
    public bool TakesMouse =>
        jumpsAt == ImGui.GetFrameCount()
        && ((jumpUp is { } u && ClickThrough.Takes(u.At, u.Size)) || (jumpDown is { } d && ClickThrough.Takes(d.At, d.Size)));

    // Offered until the line has been on screen for a moment, with the player there to see it.
    private (Vector2 At, Vector2 Size)? LeftOffButton()
    {
        onLeftOff = onDismiss = false;
        if (newSeen || toBottom || newAt is not { } line || line >= scrolled)
            return null;
        var size = new Vector2(UI.Draw.Px(34) + UI.Draw.Size(LeftOff).X + Cross, UI.Draw.Px(24));
        var at = UI.Draw.Round(ImGui.GetWindowPos() + new Vector2((ImGui.GetWindowWidth() - size.X) / 2, UI.Draw.Px(6)));
        ImGui.SetCursorScreenPos(at);
        if (ImGui.InvisibleButton("leftoff", size - new Vector2(Cross, 0)))
            pull = Math.Clamp(line - UI.Draw.Px(6), 0, most);
        onLeftOff = ImGui.IsItemHovered();
        ImGui.SetCursorScreenPos(at + new Vector2(size.X - Cross, 0));
        if (ImGui.InvisibleButton("dismiss", new Vector2(Cross, size.Y)))
            newSeen = true;
        onDismiss = ImGui.IsItemHovered();
        if (onDismiss)
            UI.Draw.Tip("Dismiss");
        return (at, size);
    }

    private const string LeftOff = "Where you left off";

    private static float Cross => UI.Draw.Px(24);

    private void DrawLeftOff(Vector2 at, Vector2 size)
    {
        var t = plugin.Theme;
        Pill(at, size, LeftOff, FontAwesomeIcon.Times, onLeftOff || onDismiss);
        var x = at.X + size.X - Cross;
        var mid = at.Y + (size.Y / 2);
        UI.Draw.Icon(FontAwesomeIcon.ArrowUp, new Vector2(x - UI.Draw.Px(10), mid), t.On, UI.Draw.Px(10));
        var half = UI.Draw.Px(6);
        ImGui.GetWindowDrawList().AddRectFilled(new Vector2(x, mid - half), new Vector2(x + 1, mid + half), Theme.Alpha(t.On, 0.35f));
    }

    private void WatchLine()
    {
        var showing = newAt is { } y && y >= scrolled && y + NewLine <= scrolled + seen;
        if (!showing || toBottom || plugin.Absence.Away)
            newInView = 0;
        else if ((newInView += ImGui.GetIO().DeltaTime) > 0.3)
            newSeen = true;
    }
}
