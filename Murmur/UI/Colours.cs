using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Murmur.UI;

public static class Colours
{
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
