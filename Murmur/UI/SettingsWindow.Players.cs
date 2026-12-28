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
            PairParts(c);
        }

        if (plugin.Alts.All.Count == 0)
            return;
        Section("Linked characters");
        LongList("alts", Linked);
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
