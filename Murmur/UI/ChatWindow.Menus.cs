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
        if (ImGui.Selectable("Send a tell"))
        {
            Answer(Convs.Tell(who.Name, who.World));
        }

        if (ImGui.Selectable("Invite to party"))
            GameActions.Invite(who.Name, who.World, elsewhere == true);
        if (hasId && elsewhere is null)
        {
            if (ImGui.Selectable("Invite from another world"))
                GameActions.Invite(who.Name, who.World, true);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("For players on another world.");
        }
        if (hasId && ImGui.Selectable("View adventurer plate"))
            GameActions.OpenPlate(who.Name, who.World);
        if (GameActions.Nearby(who.Name, who.World) is { } near)
        {
            if (ImGui.Selectable("Examine"))
                GameActions.Examine(who.Name, who.World);
            if (ImGui.Selectable("Target"))
                GameActions.Target(near);
        }

        if (pair is { Syncs: [var only] })
        {
            if (only.HasProfile && ImGui.Selectable($"{only.Plugin} profile"))
                plugin.PairStats.OpenProfile(only);
            if (ImGui.Selectable($"{(only.Paused ? "Resume" : "Pause")} in {only.Plugin}"))
                plugin.PairStats.Pause(only, !only.Paused);
            if (!only.Paused && CyclePause(ImGui.Selectable($"Cycle pause in {only.Plugin}")))
                plugin.PairStats.Cycle(only);
        }
        else
            foreach (var s in pair?.Syncs ?? [])
                SyncMenu(s);
        PairRequests();

        if (pair is { Syncs.Count: > 0, Paused: false })
            PartsMenu(pair);
        if (pair?.Syncs.Where(Reapply.IsOn).ToList() is { Count: > 0 } shown && ImGui.Selectable("Reapply their mods"))
            foreach (var s in shown)
                plugin.PairStats.Reapply(s);
        if (plugin.Config.NameColours)
            ColourMenu();
        AltMenu();
        if (who.Name != plugin.PlayerName)
        {
            var favourite = plugin.Favourites.Has(who.Name, who.World);
            if (ImGui.Selectable(favourite ? "Remove from favourites" : "Add to favourites"))
                plugin.SetFavourite(who.Name, who.World, !favourite);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("They flash in any chat.");
        }
        if (ImGui.Selectable("Show only this player"))
            ShowOnly(who.Name, who.World);
        if (ImGui.Selectable("Death roll"))
            plugin.Duel.Open(who);
        MuteMenu();
        if (ImGui.Selectable("Copy name"))
            UI.Draw.Copy(who.World.Length > 0 ? $"{who.Name}@{who.World}" : who.Name);
        if (pair is { Syncs: [var one] } && ImGui.Selectable($"Copy {one.Plugin} ID"))
            UI.Draw.Copy(one.Id);
        ImGui.Separator();
        if (GameActions.HasGameMenu(who.Name, who.World))
        {
            if (ImGui.Selectable("All options…"))
                OpenGameMenu(who.Name, who.World);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("Or right-click a name.");
        }
        else
            ImGui.TextDisabled("More options when they're nearby");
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
        var rest = plugin
            .Store.People.Where(p =>
                p != who && p.World.Length > 0 && alts.Of(who.Name, who.World)?.Who.Contains(Alts.Key(p.Name, p.World)) != true
            )
            .Take(12)
            .ToList();
        foreach (var p in rest)
        {
            using var c = ImRaii.PushColor(ImGuiCol.Text, plugin.Theme.NameColour(p.Name));
            if (UI.Draw.Option(Names.Mask.Name(p.Name), "alt" + p.Name + p.World, false, ImGuiSelectableFlags.DontClosePopups))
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

    private void SyncMenu(SyncPair s)
    {
        using var menu = ImRaii.Menu(s.Plugin);
        if (!menu)
            return;
        if (s.HasProfile && ImGui.MenuItem("Open profile"))
            plugin.PairStats.OpenProfile(s);
        if (ImGui.MenuItem(s.Paused ? "Resume" : "Pause"))
            plugin.PairStats.Pause(s, !s.Paused);
        if (!s.Paused && CyclePause(ImGui.MenuItem("Cycle pause")))
            plugin.PairStats.Cycle(s);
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
        var key = plugin.Alts.Of(who.Name, who.World) is { } g ? g.Who[0] : Alts.Key(who.Name, who.World);
        var now = plugin.Theme.NameColour(who.Name);
        var i = 0;
        foreach (var c in plugin.Theme.NameSet)
        {
            var v = ImGui.ColorConvertU32ToFloat4(c);
            if (i++ % 6 != 0)
                ImGui.SameLine();
            if (
                ImGui.ColorButton(
                    "##c" + i,
                    in v,
                    ImGuiColorEditFlags.NoTooltip | (c == now ? ImGuiColorEditFlags.None : ImGuiColorEditFlags.NoBorder),
                    new Vector2(UI.Draw.Px(22))
                )
            )
                Pick(c);
        }

        if (Colours.Edit("Pick any colour…", ref now, out var done))
        {
            plugin.Config.PeopleColours[key] = now;
            plugin.Restyle();
        }
        if (done)
            plugin.Save();
        ImGui.Separator();
        var looks = plugin.Config.PeopleLooks;
        var look = NameArt.LookOf(who.Name).Copy();
        if (Looks.Edit(look, plugin.Theme, plugin.Theme.NameColour(who.Name), out var stop))
        {
            looks[key] = look;
            plugin.Restyle();
        }
        if (stop)
            plugin.Save();
        if (
            (plugin.Config.PeopleColours.ContainsKey(key) || looks.ContainsKey(key))
            && ImGui.Selectable("Back to automatic", false, ImGuiSelectableFlags.DontClosePopups)
        )
        {
            looks.Remove(key);
            Pick(null);
        }

        void Pick(uint? c)
        {
            if (c is { } v)
                plugin.Config.PeopleColours[key] = v;
            else
                plugin.Config.PeopleColours.Remove(key);
            plugin.Restyle();
            plugin.Save();
        }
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
            if (!UI.Draw.Option(Names.Mask.Name(name), name + world, choosing.Only == (name, world)))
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
            if (UI.Draw.Option($"{Names.Mask.Name(m.Name)}, {Mutes.Left(m, DateTime.Now)}", "muted" + m.Name + m.World))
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
        if (ImGui.Selectable("Copy message"))
            UI.Draw.Copy(m.IsOwnEmote ? $"{m.Name} {m.Text}" : m.Text);
        if (m.HasSender && ImGui.Selectable("Copy with name"))
            UI.Draw.Copy($"{m.Name}: {m.Text}");
        if (toPicture is not null && ImGui.Selectable("Copy as a picture…"))
            toPicture();
        PinMenu();
        var starred = behind.TrueForAll(plugin.Stars.Has);
        if (ImGui.Selectable(starred ? "Remove the star" : "Star it"))
            plugin.Stars.Set(behind, !starred);
        if (!starred && ImGui.IsItemHovered())
            UI.Draw.Tip("Keeps it. Find it in the chat logs");
        RemindMenu(m.Conv);
        if (Convs.ReplyTarget(m.Conv, m.Type) is { } t && UI.Draw.Option("Reply in " + Names.Of(t), "reply"))
            Focus(t, "");
        if (m.Name.Length > 0 && !m.Mine && UI.Draw.Option(Names.Mask.Name(m.Name) + "…", "who"))
            OpenPlayer(m.Name, m.World);
        if (plugin.PluginTags.Of(m) is not { } from)
            return;
        ImGui.Separator();
        if (Game.PluginTags.CanOpen(from.Id) && UI.Draw.Option("Open " + from.Name, "openplugin"))
            Svc.Framework.RunOnTick(() => Game.PluginTags.Open(from.Id));
        if (m.Own.Length == 0 && UI.Draw.Option($"Give {from.Name} its own tab", "ownplugin"))
            Svc.Framework.RunOnTick(() => plugin.OwnTab(from));
        if (UI.Draw.Option("Mute " + from.Name, "muteplugin"))
        {
            plugin.MutePlugin(from.Id, true);
            stream.Mention("Muted. The filter button can undo it");
        }
    }

    private void PinMenu()
    {
        var pinned = plugin.Store.Get(Convs.Pinned);
        var together = plugin.Store.Together(behind[^1]);
        var there = behind.TrueForAll(pinned.Contains);
        if (!there && ImGui.Selectable("Pin in its own window"))
            Pin(behind);
        if (
            together.Count > behind.Count
            && !together.TrueForAll(pinned.Contains)
            && UI.Draw.Option($"Pin these {together.Count} lines", "pinall")
        )
            Pin(together);
        if (toPins is not null && ImGui.Selectable("Select lines to pin…"))
            toPins();
        if (there && ImGui.Selectable("Unpin"))
        {
            plugin.Store.Unpin(behind);
            if (plugin.Store.Get(Convs.Pinned).Count == 0)
                UnpinAll();
        }

        if (plugin.Store.Get(Convs.Pinned).Count > 1 && ImGui.Selectable("Unpin everything"))
            UnpinAll();
    }

    public void Pin(List<ChatMessage> which)
    {
        var first = plugin.Store.Get(Convs.Pinned).Count == 0;
        plugin.Store.Pin(which);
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
