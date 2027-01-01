using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility.Raii;
using Lumina.Excel.Sheets;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;

namespace Murmur.UI;

public sealed partial class ChatWindow
{
    private void DrawPopups()
    {
        if (popup.Length > 0)
        {
            ImGui.OpenPopup(popup);
            popup = "";
        }

        using var style2 = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(8)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)));
        Menu("player", PlayerMenu);
        Menu("people", PeopleMenu);
        Menu("new", NewMenu);
        Menu("leave", () =>
        {
            if (ImGui.Selectable("Leave the Novice Network"))
                plugin.Standing.LeaveNovice();
        });
        Menu("leaveparty", () =>
        {
            if (ImGui.Selectable("Leave the party") && plugin.Outbox.Send("/leave", Target.Say) is { } problem)
                Input.Fail(problem);
        });
        Menu("place", PlaceMenu);
        Menu("item", ItemMenu);
        Menu("message", MessageMenu);
    }

    private static void Menu(string name, System.Action draw)
    {
        using var p = ImRaii.Popup(name);
        if (!p)
            return;
        draw();
        Screens.KeepMenu();
    }

    private void PlayerMenu()
    {
        var pair = plugin.Side.HasPairs ? plugin.PairStats.Want(who.Name, who.World) : null;
        var (about, card) = (plugin.About(who.Name, who.World), plugin.PersonCard);
        card.Top(who.Name, who.World, about, UI.Draw.Px(200));
        card.Past(about);
        card.Syncs(about, false);
        card.Divide();
        var part = ImGui.GetCursorPosY();
        if (ImGui.Selectable("Send a tell"))
        {
            if (!TellFromHome(new Target(Chan.Tell, 0, who.Name, who.World)))
                Answer(Convs.Tell(who.Name, who.World));
        }

        InviteMenu();
        if (recruits && ImGui.Selectable("View party listing"))
            GameActions.OpenListing(who.Name, who.World);
        if (GameActions.Nearby(who.Name, who.World) is { } near)
        {
            if (ImGui.Selectable("Target"))
                GameActions.Target(near);
            if (ImGui.Selectable("Examine"))
                GameActions.Examine(who.Name, who.World);
        }

        if (hasId && ImGui.Selectable("View adventurer plate"))
            GameActions.OpenPlate(who.Name, who.World);

        UI.Draw.MenuLine(ref part);
        if (who.Name != plugin.PlayerName && plugin.Commands.Actions.Any(c => c.OnNames) && plugin.Commands.Near(who.Name, who.World))
            ActionsWith();
        if (pair is { Syncs.Count: > 0 })
            SyncMenus(pair);

        UI.Draw.MenuLine(ref part);
        if (who.Name != plugin.PlayerName)
        {
            var favourite = plugin.Favourites.Has(who.Name, who.World);
            if (ImGui.Selectable(favourite ? "Remove from favourites" : "Add to favourites"))
                plugin.SetFavourite(who.Name, who.World, !favourite);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("They flash in any chat.");
            NicknameMenu();
        }

        MoreMenu();

        UI.Draw.MenuLine(ref part);
        MuteMenu();
        if (GameActions.HasGameMenu(who.Name, who.World))
        {
            if (ImGui.Selectable("The game's menu…"))
                OpenGameMenu(who.Name, who.World);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("Or right-click a name.");
        }
        else
            ImGui.TextDisabled("The game's menu, when nearby");
    }

    private void InviteMenu()
    {
        // The game needs to be asked differently for someone on another world, and doesn't always know where they are.
        if (!hasId || elsewhere is not null)
        {
            if (ImGui.Selectable("Invite to party"))
                GameActions.Invite(who.Name, who.World, elsewhere == true);
            return;
        }

        using var menu = ImRaii.Menu("Invite to party");
        if (!menu)
            return;
        if (ImGui.Selectable("Same world"))
            GameActions.Invite(who.Name, who.World, false);
        if (ImGui.Selectable("Cross-world"))
            GameActions.Invite(who.Name, who.World, true);
    }

    private void MoreMenu()
    {
        using var menu = ImRaii.Menu("More");
        if (!menu)
        {
            (alt, altWrong) = ("", false);
            return;
        }

        if (plugin.Config is { NameColours: true, UsePeopleColours: true })
            ColourMenu();
        AltMenu();
        PairRequests();
        if (ImGui.Selectable("Death roll"))
            plugin.Duel.Open(who);
        if (ImGui.Selectable("Show only this player"))
            ShowOnly(who.Name, who.World);
        if (ImGui.Selectable("Copy name"))
            UI.Draw.Copy(who.World.Length > 0 ? $"{who.Name}@{who.World}" : who.Name);
    }

    private void MuteMenu()
    {
        if (plugin.Mutes.Find(who.Name, who.World) is { } m)
        {
            if (ImGui.Selectable($"Unmute ({Mutes.Left(m, DateTime.Now)})###unmute"))
                plugin.Unmute(m.Name, m.World);
            return;
        }

        if (who.Name == plugin.PlayerName)
            return;
        using var menu = ImRaii.Menu("Mute");
        if (!menu)
            return;
        if (ImGui.Selectable("For an hour"))
            Do(TimeSpan.FromHours(1));
        if (ImGui.Selectable("Until I log out"))
            Do(null);
        ImGui.TextDisabled(
            plugin.Alts.Of(who.Name, who.World) is null
                ? "Only in Murmur. They aren't told"
                : "Their other characters too. They aren't told"
        );

        void Do(TimeSpan? time)
        {
            plugin.Mute(who.Name, who.World, time);
            stream.Mention("Muted. The filter button can undo it");
        }
    }

    private void ActionsWith()
    {
        using var menu = ImRaii.Menu("Actions");
        if (!menu)
            return;
        foreach (var c in plugin.Commands.Actions.Where(c => c.OnNames).ToList())
        {
            if (ImGui.Selectable($"{c.Title}###act{c.Name}"))
                plugin.Commands.RunOn(c, who.Name, who.World, Input.Target, Input.Fail);
            if (c.About.Trim().Length > 0 && ImGui.IsItemHovered())
                UI.Draw.Tip(c.About);
        }
    }

    private void NicknameMenu()
    {
        var now = plugin.Nicknames.Of(who.Name, who.World);
        using var menu = ImRaii.Menu(now.Length > 0 && !Names.Mask.On ? $"Nickname: {now}###nickname" : "Nickname###nickname");
        if (!menu)
        {
            nickname = null;
            return;
        }

        if (nickname is null)
        {
            nickname = now;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(UI.Draw.Px(160));
        if (
            ImGui.InputTextWithHint(
                "##nickname",
                "Type and press Enter",
                ref nickname,
                Nicknames.Longest,
                ImGuiInputTextFlags.EnterReturnsTrue
            )
        )
            Set(nickname);
        if (now.Length > 0 && ImGui.Selectable("Remove"))
            Set("");

        void Set(string to)
        {
            plugin.SetNickname(who.Name, who.World, to);
            ImGui.CloseCurrentPopup();
        }
    }

    private void AltMenu()
    {
        using var menu = ImRaii.Menu("Same person as");
        if (!menu)
        {
            (alt, altWrong) = ("", false);
            return;
        }
        var alts = plugin.Alts;
        if (alts.Of(who.Name, who.World) is { } g)
        {
            ImGui.TextDisabled("Click one to make it the main one");
            foreach (var key in g.Who.ToList())
            {
                var (name, world) = Alts.Split(key);
                using var id = ImRaii.PushId(key);
                if (
                    UI.Draw.Option(
                        Names.Mask.On ? Names.Mask.Name(name) : $"{name}, {world}",
                        "lead",
                        key == g.Who[0],
                        ImGuiSelectableFlags.DontClosePopups,
                        new Vector2(UI.Draw.Px(210), 0)
                    )
                )
                {
                    alts.Lead(key);
                    Changed();
                }
                ImGui.SameLine();
                if (ImGui.SmallButton("Unlink"))
                {
                    alts.Unlink(key);
                    Changed();
                }
            }

            ImGui.Separator();
        }

        ImGui.SetNextItemWidth(UI.Draw.Px(210));
        if (ImGui.InputTextWithHint("##alt", "Name Surname@World", ref alt, 60, ImGuiInputTextFlags.EnterReturnsTrue))
        {
            if (Alts.Read(alt, who.World, Travel.World) is { } typed && typed != who)
            {
                Add(typed);
                alt = "";
                altWrong = false;
            }
            else
                altWrong = true;
            ImGui.SetKeyboardFocusHere(-1);
        }

        ImGui.TextDisabled(altWrong ? "Needs both names, and a world that exists" : "Type a name and press Enter, or pick");
        var linked = alts.Of(who.Name, who.World)?.Who ?? [];
        bool Fits((string Name, string World) p) =>
            p != who
            && p.World.Length > 0
            && !linked.Contains(Alts.Key(p.Name, p.World))
            && p.Name.Contains(alt.Split('@')[0].Trim(), StringComparison.OrdinalIgnoreCase);
        var alike = Alts.Alike(
                who,
                plugin
                    .Store.People.Concat(plugin.People.FriendList)
                    .Concat(plugin.People.CompanyList)
                    .Concat(plugin.Neighbours.All.Select(p => (p.Name, p.World)))
                    .Concat(plugin.Favourites.All.Concat(plugin.Nicknames.All.Keys).Select(Alts.Split))
            )
            .Where(Fits)
            .Take(8)
            .ToList();
        var rest = plugin.Store.People.Where(Fits).Except(alike).Take(12).ToList();
        if (alike.Count > 0)
            ImGui.TextDisabled("Similar names");
        foreach (var p in alike)
            Pick(p, Names.Mask.On || p.World == who.World ? Names.Mask.Name(p.Name) : $"{p.Name}, {p.World}");
        if (alike.Count > 0 && rest.Count > 0)
            ImGui.TextDisabled("Recent");
        foreach (var p in rest)
            Pick(p, Names.Mask.Name(p.Name));

        void Pick((string Name, string World) p, string shown)
        {
            using var c = ImRaii.PushColor(ImGuiCol.Text, plugin.Theme.NameColour(p.Name));
            if (UI.Draw.Option(shown, "alt" + p.Name + p.World, false, ImGuiSelectableFlags.DontClosePopups))
                Add(p);
        }

        void Add((string Name, string World) p)
        {
            alts.Link(who, p);
            Changed();
        }
        void Changed()
        {
            plugin.Restyle();
            plugin.Save();
        }
    }

    // One for each sync they are in, and what goes for both.
    private void SyncMenus(PairStats.Pair pair)
    {
        var shown = pair.Syncs.Where(Reapply.IsOn).ToList();
        if (pair.Syncs is [var only])
        {
            using var menu = ImRaii.Menu(only.Plugin);
            if (!menu)
                return;
            SyncItems(only);
            Both();
            return;
        }

        foreach (var s in pair.Syncs)
        {
            using var menu = ImRaii.Menu(s.Plugin);
            if (menu)
                SyncItems(s);
        }

        Both();

        void Both()
        {
            if (shown.Count > 0 && ImGui.Selectable("Reapply their mods"))
                foreach (var s in shown)
                    plugin.PairStats.Reapply(s);
            if (!pair.Paused)
                PartsMenu(pair);
        }
    }

    private void SyncItems(SyncPair s)
    {
        if (ImGui.MenuItem(s.Paused ? "Resume" : "Pause"))
            plugin.PairStats.Pause(s, !s.Paused);
        if (!s.Paused && CyclePause(ImGui.MenuItem("Cycle pause")))
            plugin.PairStats.Cycle(s);
        if (s.HasProfile && ImGui.MenuItem("Open profile"))
            plugin.PairStats.OpenProfile(s);
        if (ImGui.MenuItem("Copy ID"))
            UI.Draw.Copy(s.Id);
    }

    private static bool CyclePause(bool clicked)
    {
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Reloads their mods.");
        return clicked;
    }

    private void PairRequests()
    {
        if (!plugin.Side.HasPairs || Svc.ClientState.IsGPosing || who.Name == plugin.PlayerName)
            return;
        var to = plugin.PairStats.CanAsk(who.Name, who.World);
        if (to.Count == 0 || plugin.People.AddressOf(who.Name, who.World) == 0)
            return;
        if (to is [var only])
        {
            if (ImGui.Selectable($"Send {only} pair request"))
                AskToPair(only);
            return;
        }
        using var menu = ImRaii.Menu("Send pair request");
        if (!menu)
            return;
        foreach (var sync in to)
            if (ImGui.MenuItem(sync))
                AskToPair(sync);
    }

    private void AskToPair(string sync)
    {
        var there = plugin.People.AddressOf(who.Name, who.World);
        var sent = there != 0 && plugin.PairStats.AskToPair(sync, there);
        var name = Names.Mask.Name(who.Name);
        plugin.Listener.Note(sent ? $"{sync} pair request sent to {name}." : $"Could not send {name} a {sync} pair request.");
    }

    private void PartsMenu(PairStats.Pair pair)
    {
        using var menu = ImRaii.Menu("Synced from them");
        if (!menu)
            return;
        foreach (var part in SyncPair.Parts)
            if (ImGui.MenuItem(part == PairParts.Vfx ? "VFX" : part.ToString(), "", !pair.Off.HasFlag(part)))
                plugin.PairStats.Switch(pair, part);
    }

    private void ColourMenu()
    {
        using var menu = ImRaii.Menu("Name colour");
        if (!menu)
            return;
        Looks.Person(plugin, plugin.Alts.Of(who.Name, who.World) is { } g ? g.Who[0] : Alts.Key(who.Name, who.World), who.Name);
    }

    private void PlaceMenu()
    {
        if (place is not { } p)
            return;
        ImGui.TextUnformatted(p.Label);
        var here = Travel.Here();
        ImGui.TextDisabled(
            p.World.Length > 0 ? p.World
            : here.Length > 0 ? $"{here} (no world given)"
            : ""
        );
        if (p.District.Length == 0)
        {
            ImGui.TextDisabled("Which area?");
            foreach (var d in Places.Districts)
                if (ImGui.Selectable(d, false, ImGuiSelectableFlags.DontClosePopups))
                    place = p with { District = d };
        }
        else if (!Travel.Try(Travel.HasLifestream, false))
            ImGui.TextDisabled("Lifestream can take you there if you turn it on");
        else if (Travel.Try(Travel.Busy, false))
        {
            ImGui.TextDisabled("Lifestream is busy");
            if (ImGui.Selectable("Stop Lifestream"))
                Travel.Try(
                    () =>
                    {
                        Travel.Stop();
                        return true;
                    },
                    false
                );
        }
        else
        {
            if (ImGui.Selectable("Go there with Lifestream", false, ImGuiSelectableFlags.DontClosePopups))
            {
                if (Travel.Try(() => Travel.Go(p), false))
                    ImGui.CloseCurrentPopup();
                else
                    placeNote = "Lifestream didn't accept this address";
            }

            if (p.World.Length > 0 && p.World != here && ImGui.IsItemHovered())
                UI.Draw.Tip($"Travels to {p.World} first");
        }

        if (placeNote.Length > 0)
            ImGui.TextDisabled(placeNote);
        if (ImGui.Selectable("Copy address"))
            UI.Draw.Copy(Travel.Full(p));
    }

    // Behind the plus below the tabs.
    private void AskNew()
    {
        popup = "new";
        tells.Ask();
    }

    private void NewMenu()
    {
        if (ImGui.Selectable("Make your own tab"))
            plugin.Settings.NewTab();
        if (ImGui.Selectable("Write a note"))
            plugin.NoteWindow.Open();
        if (plugin.HidesTells)
            return;
        var all = tells.All();
        if (!tells.Looking && all.Count == 0)
            return;
        using var menu = ImRaii.Menu("Tells", all.Count > 0);
        if (menu)
            tells.Draw(all, Open);
    }

    private void PeopleMenu()
    {
        ImGui.TextDisabled("Show only");
        if (choosing.Only is not null && ImGui.Selectable("Everyone"))
            choosing.Close();
        var people = choosing.People;
        if (people.Count == 0)
            ImGui.TextDisabled("Nobody has talked yet");
        for (var i = 0; i < Math.Min(15, people.Count); i++)
        {
            var (name, world) = people[i];
            using var c = ImRaii.PushColor(ImGuiCol.Text, plugin.Config.NameColours ? plugin.Theme.NameColour(name) : plugin.Theme.Ink);
            if (!UI.Draw.Option(Names.Person(name, world), name + world, choosing.Only == (name, world)))
                continue;
            if (choosing == Search)
                ShowOnly(name, world);
            else
                choosing.ShowOnly(name, world);
            break;
        }

        if (plugin.Mutes.All.Count + plugin.Config.MutedPlugins.Count == 0)
            return;
        ImGui.Separator();
        ImGui.TextDisabled("Muted. Click to undo");
        foreach (var id in plugin.Config.MutedPlugins.ToList())
            if (UI.Draw.Option(plugin.PluginTags.NameOf(id), "mutedplugin" + id))
                plugin.MutePlugin(id, false);
        foreach (var m in plugin.Mutes.All.ToList())
            if (UI.Draw.Option($"{Names.Person(m.Name, m.World)}, {Mutes.Left(m, DateTime.Now)}", "muted" + m.Name + m.World))
                plugin.Unmute(m.Name, m.World);
    }

    private void ItemMenu()
    {
        if (item is null)
            return;
        ImGui.TextUnformatted(ItemName(item));
        if (ImGui.Selectable("Link in chat"))
        {
            if (GameActions.LinkItem(item.RawItemId))
                plugin.Box.Insert("<item> ");
            plugin.Box.Focus();
        }

        if (
            item.Kind != Dalamud.Utility.ItemKind.EventItem
            && Svc.Data.GetExcelSheet<Item>().GetRowOrDefault(item.ItemId) is { EquipSlotCategory.RowId: > 0 }
            && ImGui.Selectable("Try on")
        )
            GameActions.TryOn(item.ItemId);
        if (ImGui.Selectable("Copy name"))
            UI.Draw.Copy(ItemName(item));
    }

    private void MessageMenu()
    {
        if (message is not { } m)
            return;
        var part = ImGui.GetCursorPosY();
        if (Convs.ReplyTarget(m.Conv, m.Type) is { } t && UI.Draw.Option("Reply in " + Names.Of(t), "reply"))
            Focus(t, "");
        if (m.Name.Length > 0 && !m.Mine && UI.Draw.Option(Names.Person(m.Name, m.World) + "…", "who"))
            OpenPlayer(m.Name, m.World);

        UI.Draw.MenuLine(ref part);
        if (copySelected is not null && ImGui.Selectable("Copy selected text"))
            copySelected();
        if (ImGui.Selectable("Copy message"))
            UI.Draw.Copy(m.IsOwnEmote ? $"{m.Name} {m.Text}" : m.Said);
        CopyMenu(m);

        if (m.IsNote)
        {
            UI.Draw.MenuLine(ref part);
            NoteMenu(m);
            return;
        }

        KeepMenu(m);

        UI.Draw.MenuLine(ref part);
        HomeMenu(m);
        if (plugin.PluginTags.Of(m) is { } from)
            PluginMenu(m, from);
    }

    private void CopyMenu(ChatMessage m)
    {
        if (!m.HasSender && toPicture is null)
            return;
        using var menu = ImRaii.Menu("Copy");
        if (!menu)
            return;
        if (m.HasSender && ImGui.Selectable("With name"))
            UI.Draw.Copy($"{m.Name}: {m.Text}");
        if (toPicture is not null && ImGui.Selectable("As a picture…"))
            toPicture();
    }

    private void KeepMenu(ChatMessage m)
    {
        using var menu = ImRaii.Menu("Keep");
        if (!menu)
            return;
        PinItems();
        var starred = behind.TrueForAll(plugin.Stars.Has);
        if (ImGui.Selectable(starred ? "Remove the star" : "Star it"))
            plugin.Stars.Set(behind, !starred);
        if (!starred && ImGui.IsItemHovered())
            UI.Draw.Tip("Starred messages are in the chat logs.");
        RemindMenu(m.Conv);
    }

    private void PluginMenu(ChatMessage m, Murmur.Text.PluginIcon from)
    {
        using var menu = ImRaii.Menu(from.Name + "###fromplugin");
        if (!menu)
            return;
        if (Game.PluginTags.CanOpen(from.Id) && ImGui.Selectable("Open"))
            Svc.Framework.RunOnTick(() => Game.PluginTags.Open(from.Id));
        if (m.Own.Length == 0 && ImGui.Selectable("Give it its own tab"))
            Svc.Framework.RunOnTick(() => plugin.OwnTab(from));
        if (ImGui.Selectable("Mute"))
        {
            plugin.MutePlugin(from.Id, true);
            stream.Mention("Muted. The filter button can undo it");
        }
    }

    private void NoteMenu(ChatMessage m)
    {
        if (plugin.Notes.Of(m) is not { } note)
            return;
        if (ImGui.Selectable("Edit…"))
            plugin.NoteWindow.Open(note);
        if (ImGui.Selectable("Unpin"))
            plugin.Notes.Show(note, false);
        if (plugin.Store.Get(Convs.Pinned).Count > 1 && ImGui.Selectable("Unpin everything"))
            UnpinAll();
    }

    // Says what it counts as in the settings, too.
    private void HomeMenu(ChatMessage m)
    {
        if (Array.Find(Kind.All, k => k.Id == m.Kind) is not { } kind)
            return;
        var there = Kind.Has(plugin.Config.HomeFrom!, kind.Id);
        if (ImGui.Selectable($"{(there ? "Leave out of" : "Show in")} Home ({kind.Name})###inhome"))
            Svc.Framework.RunOnTick(() => plugin.ShowInHome(kind.Id, !there));
    }

    private void PinItems()
    {
        var pinned = plugin.Store.Get(Convs.Pinned);
        var several = pinned.Count > 1;
        var there = behind.TrueForAll(pinned.Contains);
        if (there && ImGui.Selectable("Unpin"))
        {
            plugin.Store.Unpin(behind);
            if (plugin.Store.Get(Convs.Pinned).Count == 0)
                UnpinAll();
        }

        var together = plugin.Store.Together(behind[^1]);
        if (!there && ImGui.Selectable(behind.Count > 1 ? $"Pin these {behind.Count} messages" : "Pin it"))
            Pin(behind);
        if (together.Count > behind.Count && !together.TrueForAll(pinned.Contains) && ImGui.Selectable($"Pin all {together.Count} lines"))
            Pin(together);
        if (toPins is not null && ImGui.Selectable("Choose lines to pin…"))
            toPins();
        if (there ? several : pinned.Count > 0)
            if (ImGui.Selectable("Unpin everything"))
                UnpinAll();
    }

    public void Pin(List<ChatMessage> which)
    {
        var first = plugin.Store.Get(Convs.Pinned).Count == 0;
        plugin.Store.Pin(which);
        ShowPins(first);
    }

    public void ShowPins(bool first)
    {
        // Unless it was put back in this window.
        if (first || plugin.Config.Popouts.Contains(Convs.Pinned))
            Svc.Framework.RunOnTick(() =>
            {
                if (plugin.Panels.ShowPins())
                    stream.Mention("Pinned. Its pointer button lets you move it");
            });
    }

    private static string ItemName(ItemPayload i) =>
        i.Kind == Dalamud.Utility.ItemKind.EventItem
            ? Svc.Data.GetExcelSheet<EventItem>().GetRowOrDefault(i.ItemId)?.Name.ExtractText() ?? "Item"
            : (Svc.Data.GetExcelSheet<Item>().GetRowOrDefault(i.ItemId)?.Name.ExtractText() ?? "Item") + (i.IsHQ ? " (HQ)" : "");

    public void ItemTip(ItemPayload i)
    {
        Screens.TipInGame();
        ImGui.BeginTooltip();
        if (Svc.Data.GetExcelSheet<Item>().GetRowOrDefault(i.ItemId) is { } row && i.Kind != Dalamud.Utility.ItemKind.EventItem)
        {
            if (Svc.Textures.GetFromGameIcon(new GameIconLookup(row.Icon, i.IsHQ)).GetWrapOrDefault() is { } tex)
            {
                ImGui.Image(tex.Handle, new Vector2(UI.Draw.Px(38)));
                ImGui.SameLine();
            }

            using (ImRaii.Group())
            {
                ImGui.TextUnformatted(ItemName(i));
                var kind = row.ItemUICategory.ValueNullable?.Name.ExtractText() ?? "";
                ImGui.TextDisabled(row.EquipSlotCategory.RowId > 0 ? $"{kind}, item level {row.LevelItem.RowId}" : kind);
            }
        }
        else
            ImGui.TextUnformatted(ItemName(i));

        ImGui.EndTooltip();
    }
}
