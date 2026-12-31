using Dalamud.Bindings.ImGui;
using Murmur.Core;

namespace Murmur.UI;

public static class Looks
{
    // Everything about how someone's name looks.
    public static void Person(Plugin plugin, string key, string name)
    {
        var (colours, looks) = (plugin.Config.PeopleColours, plugin.Config.PeopleLooks);
        if (Colours.Choose(plugin.Theme, plugin.Theme.FullColour(name), 6, out var now, out var done))
        {
            colours[key] = now;
            plugin.Config.PeopleOff.Remove(key);
            plugin.Restyle();
        }

        ImGui.Separator();
        var look = NameArt.LookOf(name).Copy();
        if (Edit(look, plugin.Theme, plugin.Theme.FullColour(name), out var stop))
        {
            looks[key] = look;
            plugin.Config.PeopleOff.Remove(key);
            plugin.Restyle();
        }

        if (done || stop)
            plugin.Save();
        if (
            (colours.ContainsKey(key) || looks.ContainsKey(key))
            && ImGui.Selectable("Back to automatic", false, ImGuiSelectableFlags.DontClosePopups)
        )
            Forget(plugin, key);
    }

    public static void Forget(Plugin plugin, string key)
    {
        plugin.Config.PeopleColours.Remove(key);
        plugin.Config.PeopleLooks.Remove(key);
        plugin.Config.PeopleOff.Remove(key);
        plugin.Restyle();
        plugin.Save();
    }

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
