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
        onLeftOff;

    // Offered until the line has been on screen for a moment, with the player there to see it.
    private (Vector2 At, Vector2 Size)? LeftOffButton()
    {
        onLeftOff = false;
        if (newSeen || toBottom || newAt is not { } line || line >= scrolled)
            return null;
        var size = new Vector2(UI.Draw.Px(34) + UI.Draw.Size(LeftOff).X, UI.Draw.Px(24));
        var at = UI.Draw.Round(ImGui.GetWindowPos() + new Vector2((ImGui.GetWindowWidth() - size.X) / 2, UI.Draw.Px(6)));
        ImGui.SetCursorScreenPos(at);
        if (ImGui.InvisibleButton("leftoff", size))
            pull = Math.Clamp(line - UI.Draw.Px(6), 0, most);
        onLeftOff = ImGui.IsItemHovered();
        return (at, size);
    }

    private const string LeftOff = "Where you left off";

    private void DrawLeftOff(Vector2 at, Vector2 size) => Pill(at, size, LeftOff, FontAwesomeIcon.ArrowUp, onLeftOff);

    private void WatchLine()
    {
        var showing = newAt is { } y && y >= scrolled && y + NewLine <= scrolled + seen;
        if (!showing || toBottom || plugin.Absence.Away)
            newInView = 0;
        else if ((newInView += ImGui.GetIO().DeltaTime) > 0.3)
            newSeen = true;
    }
}
