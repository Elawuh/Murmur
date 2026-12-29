using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void Players(Configuration c)
    {
        Check("Focus target on name hover", ref c.HoverFocus, "Nearby players only, and not in combat.");
        Check("Online status on friends' tells", ref c.OnlineDots);
        Check("Show Moodles", ref c.Moodles, "For players you're paired with. Needs the Moodles plugin.");

        if (OtherPlugins.IsOn(NameChanges.PlayerTrack))
            Check("Follow new names and worlds", ref c.FollowNames, "From PlayerTrack. Colours, tells, links and mutes move along.");

        Section("Side tabs");
        Check("Nearby players", ref c.ZoneTab, "Not in PvP.");
        if (c.ZoneTab)
        {
            using var indent = ImRaii.PushIndent();
            Check("Friends and pairs first", ref c.FriendsFirst);
        }

        Check("Who's targeting me", ref c.Watchers, "Not in PvP.");
        if (c.Watchers)
        {
            using var indent = ImRaii.PushIndent();
            Check("Popup", ref c.WatchPopup, "When someone new targets you.");
            Check("Include party members", ref c.WatchParty);
            Check("Eye icon on their messages", ref c.EyeIcon);
        }

        if (People.SyncOn)
            Check("Sync pairs", ref c.PairTab, "Memory, triangles, sounds, profiles and pausing.");
        if (People.SyncOn && c.PairTab)
        {
            using var indent = ImRaii.PushIndent();
            Check("IDs and notes", ref c.PairIds, "Below each name. Notes are the ones you wrote in Lightless or PlayerSync.");
            Check("Active syncshells", ref c.PairShells, "Your syncshells with someone nearby, to pause them.");
            PairParts(c);
        }
        if (c.PreferSync.Length > 0 || People.SyncPlugins.All(s => OtherPlugins.IsOn(s.Plugin)))
            Preferred(c);

        Section("Favourites");
        ImGui.TextDisabled(
            plugin.Favourites.All.Count == 0
                ? "They flash in any chat. Right-click a name to add someone."
                : "What they say flashes in any chat."
        );
        LongList("favourites", Favourites);

        if (plugin.Alts.All.Count == 0)
            return;
        Section("Linked characters");
        LongList("alts", Linked);
    }

    private void Preferred(Configuration c)
    {
        const string None = "Neither",
            Label = "Preferred sync",
            Help =
                "People you have in both are paused in the other one. They resume there when this one disconnects or they go offline in it.";
        Learn(Label, Help);
        ImGui.SetNextItemWidth(UI.Draw.Px(130));
        using (var combo = ImRaii.Combo(Label, c.PreferSync.Length > 0 ? c.PreferSync : None))
            if (combo)
                foreach (var name in People.SyncPlugins.Select(s => s.Name).Prepend(""))
                    if (ImGui.Selectable(name.Length > 0 ? name : None, c.PreferSync == name) && c.PreferSync != name)
                    {
                        c.PreferSync = name;
                        plugin.PreferredSync.Changed();
                        plugin.Save();
                    }
        PointAt(Label);
        if (ImGui.IsItemHovered())
            UI.Draw.Tip(Help);
        if (c.PreferSync != SyncInside.PlayerSync)
            return;
        using var indent = ImRaii.PushIndent();
        Check(
            "Count ZoneSync",
            ref c.PreferZone,
            "Also pauses people in Lightless who are only in PlayerSync through ZoneSync. They resume when you meet without it.",
            plugin.PreferredSync.Changed
        );
    }

    private void Favourites()
    {
        foreach (var key in plugin.Favourites.All.ToList())
        {
            using var id = ImRaii.PushId(key);
            var (name, world) = Alts.Split(key);
            UI.Draw.Words(Names.Mask.On || world.Length == 0 ? Names.Mask.Name(name) : $"{name}, {world}");
            ImGui.SameLine();
            if (ImGui.SmallButton("Remove"))
                plugin.SetFavourite(name, world, false);
        }
    }

    private void Linked()
    {
        foreach (var g in plugin.Alts.All.ToList())
        {
            using var id = ImRaii.PushId(g.Who[0]);
            UI.Draw.Words(string.Join(", ", g.Who.Select(w => Names.Mask.Name(Alts.Split(w).Name))));
            ImGui.SameLine();
            if (ImGui.SmallButton("Unlink"))
            {
                plugin.Alts.Remove(g);
                plugin.Restyle();
                plugin.Save();
            }
        }
    }
}
