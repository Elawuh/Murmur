using Dalamud.Bindings.ImGui;
using Murmur.Core;

namespace Murmur.UI;

public static class Looks
{
    public static bool Edit(NameLook look, Theme t, uint colour, out bool done)
    {
        done = false;
        var changed = false;
        if (ImGui.Checkbox("Glow", ref look.Glow))
            changed = done = true;
        if (look.Glow && colour != 0)
            changed |= Colour("##glow", ref look.GlowColour, colour, ref done);
        if (ImGui.Checkbox("Gradient", ref look.Gradient))
            changed = done = true;
        if (look.Gradient && colour != 0)
            changed |= Colour("##to", ref look.To, NameArt.Partner(t, colour), ref done);
        if ((look.Glow || look.Gradient) && ImGui.Checkbox("Animated", ref look.Moves))
            changed = done = true;
        return changed;
    }

    private static bool Colour(string id, ref uint colour, uint automatic, ref bool done)
    {
        ImGui.SameLine();
        var now = colour != 0 ? colour : automatic;
        var changed = Colours.Edit(id, ref now, out var stop);
        if (changed)
            colour = now;
        done |= stop;
        return changed;
    }
}
