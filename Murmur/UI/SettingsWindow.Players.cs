using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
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

    private void ListIcons(Configuration c)
    {
        OwnIcon[] kinds =
        [
            new("Friend icons", "", c.ListFriend, on => c.ListFriend = on, FontAwesomeIcon.UserFriends, Convs.Party),
            new("Free Company icons", "", c.ListCompany, on => c.ListCompany = on, FontAwesomeIcon.Flag, Convs.Company),
            new("Sync icons", "On your pairs.", c.ListSync, on => c.ListSync = on, FontAwesomeIcon.Link, ""),
            new("Lightfinder icons", "", c.ListFinder, on => c.ListFinder = on, SyncLook.Finder, ""),
        ];
        IconMenu("Icons in lists", kinds, ref c.ListIcons, ref c.SeveralInLists);
    }

    // One of Murmur's own icons.
    private sealed record OwnIcon(string Name, string Help, bool On, Action<bool> Set, FontAwesomeIcon Icon, string Like);

    private void ChatIcons(Configuration c)
    {
        OwnIcon[] kinds =
        [
            new("Job icons", "In party, alliance and battle.", c.JobIcons, on => c.JobIcons = on, FontAwesomeIcon.Khanda, " "),
            new("Friend icons", "", c.FriendIcon, on => c.FriendIcon = on, FontAwesomeIcon.UserFriends, Convs.Party),
            new("Free Company icons", "Outside FC chat.", c.CompanyIcon, on => c.CompanyIcon = on, FontAwesomeIcon.Flag, Convs.Company),
            new("Sync icons", "On your pairs.", c.SyncIcon, on => c.SyncIcon = on, FontAwesomeIcon.Link, ""),
            new("World icons", "From other worlds.", c.WorldIcon, on => c.WorldIcon = on, FontAwesomeIcon.Globe, " "),
        ];
        IconMenu("Icons in chat", kinds, ref c.ChatStatusIcons, ref c.SeveralInChat);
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

    private void IconMenu(string label, OwnIcon[] kinds, ref List<uint> now, ref bool many)
    {
        if (!People.SyncOn)
            kinds = [.. kinds.Where(k => k.Icon is not FontAwesomeIcon.Link && k.Icon != SyncLook.Finder)];
        foreach (var k in kinds)
            Learn(k.Name, k.Help);
        Label(label);
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        using var combo = ImRaii.Combo(
            "##" + label,
            now.Count + kinds.Count(k => k.On) is > 0 and var count ? $"{count} of {Statuses.All.Count + kinds.Length}" : "None",
            ImGuiComboFlags.HeightLarge
        );
        if (!combo)
        {
            foreach (var k in kinds)
                PointAt(k.Name);
            return;
        }

        if (ImGui.SmallButton("All"))
            Every(ref now, [.. Statuses.All]);
        ImGui.SameLine();
        if (ImGui.SmallButton("None"))
            Every(ref now, []);
        var room = new string(' ', (int)MathF.Ceiling(UI.Draw.Px(20) / ImGui.CalcTextSize(" ").X));
        var t = plugin.Theme;
        foreach (var k in kinds)
        {
            var on = k.On;
            if (ImGui.Checkbox(room + k.Name.Replace(" icons", ""), ref on))
            {
                k.Set(on);
                plugin.Save();
            }
            if (k.Help.Length > 0 && ImGui.IsItemHovered())
                UI.Draw.Tip(k.Help);
            UI.Draw.Icon(
                k.Icon,
                Spot(),
                k.Like switch
                {
                    "" => t.Lightless,
                    " " => t.Dim,
                    _ => t.Colour(k.Like),
                },
                UI.Draw.Px(11)
            );
        }

        ImGui.Separator();
        if (ImGui.Checkbox("Several statuses per person", ref many))
            plugin.Save();
        foreach (var s in Statuses.All)
        {
            var on = now.Contains(s);
            if (ImGui.Checkbox($"{room}{StatusLook.Called(s)}##{s}", ref on))
                Set(ref now, on ? [.. now, s] : now.FindAll(o => o != s));
            StatusLook.Draw(plugin.EmojiArt, s, Spot(), UI.Draw.Px(15), 1);
        }

        // Between the box and the name.
        static System.Numerics.Vector2 Spot()
        {
            var tall = ImGui.GetItemRectSize().Y;
            var x = tall + ImGui.GetStyle().ItemInnerSpacing.X + UI.Draw.Px(8);
            return ImGui.GetItemRectMin() + new System.Numerics.Vector2(x, tall / 2);
        }

        void Every(ref List<uint> all, List<uint> to)
        {
            foreach (var k in kinds)
                k.Set(to.Count > 0);
            Set(ref all, to);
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
