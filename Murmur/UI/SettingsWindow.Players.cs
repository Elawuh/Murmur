using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void Status(Configuration c)
    {
        Check("Focus target on name hover", ref c.HoverFocus, "Not in combat.");
        Check("Friends' online status", ref c.OnlineDots, "A dot on their tell tabs.");
        Check("Party listing in menus", ref c.ListingMenu, "On friends and people near you who are recruiting.");
        Check("Show Moodles", ref c.Moodles, "Needs the Moodles plugin.");
        FollowNames(c);
        ListIcons(c);
        ChatIcons(c);
    }

    private void ListIcons(Configuration c) => StatusIcons("Icons in lists", ref c.ListIcons, ref c.SeveralInLists);

    private void ChatIcons(Configuration c)
    {
        StatusIcons("Icons in chat", ref c.ChatStatusIcons, ref c.SeveralInChat);
        Check("Mentors and sprouts only in Novice Network", ref c.NoviceOnly, "Returners too.");
    }

    private void SideTabs(Configuration c)
    {
        Check("Who's online", ref c.OnlineTab, "Friends, free company and linkshells.");
        Check("Nearby players", ref c.ZoneTab, "Not in PvP.");
        if (c.ZoneTab)
        {
            using var indent = ImRaii.PushIndent();
            Check("Friends and pairs first", ref c.FriendsFirst);
        }

        if (c.OnlineTab || c.ZoneTab)
            ListIcons(c);

        Check("Who's targeting me", ref c.Watchers, "Not in PvP.");
        if (c.Watchers)
        {
            using var indent = ImRaii.PushIndent();
            Check("Popup", ref c.WatchPopup, "When someone new targets you.");
            Check("Include party members", ref c.WatchParty);
            Check("Eye icon on their messages", ref c.EyeIcon);
        }

        if (People.SyncOn)
            SyncPairs(c);
        if (People.SyncOn && c.PairTab)
        {
            using var indent = ImRaii.PushIndent();
            Check("IDs and notes", ref c.PairIds, "From Lightless and PlayerSync.");
            Check("Your syncshells", ref c.PairShells, "Ones with someone nearby, or paused.");
            PairParts(c);
            Preferred(c);
        }
    }

    private void StatusIcons(string label, ref List<uint> now, ref bool many)
    {
        Label(label);
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        using var combo = ImRaii.Combo(
            "##" + label,
            now.Count == 0 ? "None" : $"{now.Count} of {Statuses.All.Count}",
            ImGuiComboFlags.HeightLarge
        );
        if (!combo)
            return;
        if (ImGui.SmallButton("All"))
            Set(ref now, [.. Statuses.All]);
        ImGui.SameLine();
        if (ImGui.SmallButton("None"))
            Set(ref now, []);
        if (ImGui.Checkbox("Several per person", ref many))
            plugin.Save();
        ImGui.Separator();
        var room = new string(' ', (int)MathF.Ceiling(UI.Draw.Px(20) / ImGui.CalcTextSize(" ").X));
        foreach (var s in Statuses.All)
        {
            var on = now.Contains(s);
            if (ImGui.Checkbox($"{room}{StatusLook.Called(s)}##{s}", ref on))
                Set(ref now, on ? [.. now, s] : now.FindAll(o => o != s));
            var (from, tall) = (ImGui.GetItemRectMin(), ImGui.GetItemRectSize().Y);
            var x = tall + ImGui.GetStyle().ItemInnerSpacing.X + UI.Draw.Px(8);
            StatusLook.Draw(plugin.EmojiArt, s, from + new System.Numerics.Vector2(x, tall / 2), UI.Draw.Px(15), 1);
        }

        void Set(ref List<uint> all, List<uint> to)
        {
            all = to;
            plugin.Save();
        }
    }

    private void NicknamePart(Configuration c)
    {
        if (plugin.Nicknames.All.Count == 0)
            ImGui.TextDisabled("Nobody has one yet. Click a name in chat to give them one.");
        LongList("nicknames", NicknameList);
    }

    private void FavouritePart(Configuration c)
    {
        ImGui.TextDisabled(
            plugin.Favourites.All.Count == 0
                ? "Nobody yet. Click a name in chat to add them. What they say then flashes in any chat."
                : "What they say flashes in any chat."
        );
        LongList("favourites", Favourites);
    }

    private void FollowNames(Configuration c)
    {
        if (OtherPlugins.IsOn(NameChanges.PlayerTrack))
            Check("Follow name changes", ref c.FollowNames, "World changes too, from PlayerTrack.");
    }

    private void Preferred(Configuration c)
    {
        const string None = "Neither",
            Label = "Preferred sync",
            Help = "Pauses people in the other one while they're online in this one.";
        if (c.PreferSync.Length == 0 && !People.SyncPlugins.All(s => OtherPlugins.IsOn(s.Plugin)))
            return;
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
        Check("Count ZoneSync", ref c.PreferZone, "Also for people you only meet there.", plugin.PreferredSync.Changed);
    }

    private void NicknameList()
    {
        var all = plugin.Nicknames.All.OrderBy(n => n.Value, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var (key, now) in all)
        {
            using var id = ImRaii.PushId(key);
            var (name, world) = Alts.Split(key);
            var text = now;
            ImGui.SetNextItemWidth(UI.Draw.Px(170));
            ImGui.InputText("##nickname", ref text, Nicknames.Longest);
            // In between it would be moved about in the list.
            if (ImGui.IsItemDeactivatedAfterEdit() && text != now)
                plugin.SetNickname(name, world, text);
            ImGui.SameLine();
            if (ImGui.Button("Remove"))
                plugin.SetNickname(name, world, "");
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextDisabled(Names.Mask.On || world.Length == 0 ? Names.Mask.Name(name) : $"{name}, {world}");
        }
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
            using var id = ImRaii.PushId(g.Who.FirstOrDefault() ?? "");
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
