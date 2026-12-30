using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Murmur.UI;

public static class Colours
{
    // The theme's colours, and any other.
    public static bool Choose(Theme t, uint now, int across, out uint picked, out bool done)
    {
        (picked, done) = (now, false);
        for (var i = 0; i < t.NameSet.Count; i++)
        {
            var c = t.NameSet[i];
            if (i % across > 0)
                ImGui.SameLine(0, Draw.Px(3));
            var edge = c == now ? ImGuiColorEditFlags.None : ImGuiColorEditFlags.NoBorder;
            if (
                ImGui.ColorButton(
                    "##c" + i,
                    ImGui.ColorConvertU32ToFloat4(c),
                    ImGuiColorEditFlags.NoTooltip | edge,
                    new Vector2(Draw.Px(22))
                )
            )
                (picked, done) = (c, true);
        }

        return Edit("Pick any colour…", ref picked, out var stop) | (done |= stop);
    }

    public static bool Edit(string label, ref uint colour, out bool done)
    {
        var v = ImGui.ColorConvertU32ToFloat4(colour);
        var c = new Vector3(v.X, v.Y, v.Z);
        var changed = ImGui.ColorEdit3(label, ref c, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.PickerHueWheel);
        done = ImGui.IsItemDeactivatedAfterEdit();
        if (changed)
            colour = ImGui.ColorConvertFloat4ToU32(new Vector4(c, 1));
        return changed;
    }
}
