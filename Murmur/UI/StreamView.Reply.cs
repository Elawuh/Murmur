using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class StreamView
{
    // The text box below these messages, if there is one.
    public ChatInput? Box;

    // Only offered where it would change something: the message under the mouse goes somewhere else than the text box does.
    // The flag keeps it there while it is being clicked.
    private Target? OtherChannel(Block b, Vector2 at, float width)
    {
        var mouse = ImGui.GetMousePos();
        return
            Box is not null
            && chosen is null
            && mouse.Y >= at.Y
            && mouse.Y < at.Y + b.Size.Y
            && mouse.X >= at.X
            && mouse.X < at.X + width + UI.Draw.Px(3)
            && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)
            && !b.First.Mine
            && b.First.EmoteAtMe == 0
            && b.First.Name.Length > 0
            && !Convs.IsEvents(b.First.Conv)
            && Convs.ReplyTarget(b.First.Conv, b.First.Type) is { } target
            && target.Prefix != Box.Target.Prefix
            && Box.Takes(target)
            ? target
            : null;
    }

    // On the corner of the bubble, or next to a line without one. Leaves room for the eye.
    private static Vector2 Corner(Block b, bool looking) =>
        b.Flat
            ? new Vector2(b.Size.X + UI.Draw.Px(looking ? 20 : 8), b.Size.Y / 2)
            : new Vector2(b.Size.X + (looking ? UI.Draw.Px(16) : 0), UI.Draw.Px(7));

    // Placed before the text, which would take the click otherwise, and drawn after it.
    private bool ReplyButton(Target target, Vector2 middle)
    {
        var was = ImGui.GetCursorPos();
        ImGui.SetCursorPos(middle - new Vector2(UI.Draw.Px(8)));
        var hit = ImGui.InvisibleButton("reply", new Vector2(UI.Draw.Px(16)));
        var hover = ImGui.IsItemHovered();
        ImGui.SetCursorPos(was);
        if (hover)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            UI.Draw.Tip((target.Chan == Chan.Tell ? "Reply to " : "Reply in ") + Names.Of(target));
        }

        if (hit)
            Box!.ReplyTo(target);
        return hover;
    }

    private void DrawReply(Target target, Vector2 middle, bool hover)
    {
        var t = plugin.Theme;
        var colour = t.Colour(target);
        var dl = ImGui.GetWindowDrawList();
        dl.AddCircleFilled(middle, UI.Draw.Px(8), t.Bg);
        dl.AddCircleFilled(middle, UI.Draw.Px(7), hover ? Theme.Mix(colour, t.Ink, 0.35f) : colour);
        UI.Draw.Icon(FontAwesomeIcon.Reply, middle, t.Bg, UI.Draw.Px(8));
    }
}
