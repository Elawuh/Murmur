using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Lumina.Excel.Sheets;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // Busy, away, in group pose and the rest: in the list of who is online, around you, and on names in chat.
    private void TestStatus()
    {
        var (c, side, here) = (plugin.Config, plugin.Side, plugin.HomeWorld);
        var rows = Svc.Data.GetExcelSheet<OnlineStatus>();
        string Name(int row) => rows.GetRow((uint)row).Name.ExtractText();
        Ok(
            "status: the game's own numbers",
            (Name(Statuses.Busy), Name(Statuses.Away), Name(Statuses.Posing), Name(Statuses.Online), Name(Statuses.Offline))
                == ("Busy", "Away from Keyboard", "Camera Mode", "Online", "Offline")
        );
        const ulong On = 1ul << Statuses.Online;
        Ok(
            "status: each from its bit, the first of several",
            Online.FromState(On | (1ul << 12)) == Presence.Busy
                && Online.FromState(On | (1ul << 18)) == Presence.Posing
                && Online.FromState(On | (1ul << 17) | (1ul << 18)) == Presence.Away
                && Online.FromState(On | (1ul << 12) | (1ul << 17)) == Presence.Busy
                && Online.FromState(On | (1ul << 22)) == Presence.Online
        );
        Ok(
            "status: of several the one that the game would show, if it's wanted",
            First(On) == 0
                && First(On | (1ul << 27)) == 27
                && First(On | (1ul << 27) | (1ul << 21)) == 21
                && First(On | (1ul << 27) | (1ul << 17) | (1ul << 18)) == Statuses.Away
                && First(0) == 0
                && First(On | (1ul << 38)) == 38
                && Statuses.In(On | (1ul << 12) | (1ul << 27), [27]).SequenceEqual([27u])
                && !Statuses.In(On | (1ul << 39), [36]).Any()
        );
        uint First(ulong bits) => Statuses.In(bits, [.. Statuses.All]).FirstOrDefault();
        Ok(
            "status: and from what someone shows",
            new uint[] { 12, 17, 18, 47, 0, 22 }
                .Select(Online.FromRow)
                .SequenceEqual([Presence.Busy, Presence.Away, Presence.Posing, Presence.Online, Presence.Online, Presence.Online])
        );
        Ok(
            "status: each has an icon",
            Statuses.All is { Count: > 20 } every
                && every.All(s => IconArt.Load(Statuses.Icon(s), 15) is not null && Statuses.Name(s).Length > 0)
        );

        var r = plugin.Roster;
        var was = (r.Find, r.Ready, r.Ask, r.Read, r.Complete, plugin.Neighbours.Read, plugin.People.ReadStates, Roster.Settles);
        (string Name, Presence Is, uint Status)[] people =
        [
            ("Hale Winter", Presence.Busy, 12),
            ("Juno Farrow", Presence.Away, 17),
            ("Miri Ashdown", Presence.Posing, 18),
            ("Nell Ashby", Presence.Online, 27),
            ("Odile Pemberton", Presence.Online, 21),
            ("Sela Marsh", Presence.Online, 47),
        ];
        (r.Find, r.Ready, r.Ask, r.Complete) = (() => [], _ => true, _ => true, _ => null);
        Roster.Settles = TimeSpan.FromSeconds(0.1);
        r.Read = _ => people.Select(p => new RosterList.Entry(p.Name, here, p.Is, "Mist", On | Statuses.Bit(p.Status))).ToList();
        plugin.Neighbours.Read = () => people.Select((p, i) => new Neighbours.Person(p.Name, here, 3 + i, p.Is, Statuses.Bit(p.Status)));
        r.Clear();
        c.OnlineOpen = [Roster.Friends];
        side.Show("");
        plugin.Window.Open(Convs.Home);
        Thread.Sleep(1100);
        foreach (var all in new[] { false, true })
        {
            c.ListIcons = all ? [.. Statuses.All] : [Statuses.Busy, Statuses.Away, Statuses.Posing];
            side.Show(SidePanel.Online);
            for (var i = 0; i < 60 && r.Of(Roster.Friends) is null; i++)
            {
                Frames(2);
                Thread.Sleep(40);
            }
            Look("friends", all);
            Ok("status: all of them count as online", r.Number(Roster.Friends) == "6", r.Number(Roster.Friends));
            side.Show(SidePanel.Zone);
            Look("around", all);
            side.Show("");
        }
        // One each to begin with. Several for one person when wanted, as far as there is room.
        Ok("status: one each to begin with", new Configuration() is { SeveralInLists: false, SeveralInChat: false });
        c.SeveralInLists = true;
        var usual = r.Read;
        r.Read = _ =>
            people
                .Select(p => new RosterList.Entry(
                    p.Name,
                    here,
                    p.Is,
                    "Mist, Ward 12",
                    On | Statuses.Bit(p.Status) | Statuses.Bit(27) | Statuses.Bit(36)
                ))
                .ToList();
        r.Clear();
        c.ListIcons = [.. Statuses.All];
        side.Show(SidePanel.Online);
        for (var i = 0; i < 60 && r.Of(Roster.Friends) is null; i++)
        {
            Frames(2);
            Thread.Sleep(40);
        }

        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(6);
        Shot("99s-status-several");
        var line = Paint.Find("Hale")!.Value.Y;
        List<uint> InLine() =>
            new uint[] { 12, 27, 36 }
                .Where(s => Icons(s).Exists(i => Math.Abs(i.Y - line) < Draw.Px(10)))
                .ToList();
        Ok("status: several for one person", InLine().SequenceEqual([12u, 27u, 36u]), InLine());
        Ok(
            "status: all of them in words",
            Tip("Hale Winter") is var both && both.Contains("Busy") && both.Contains("Mentor") && both.Contains("PartyLeader")
        );
        c.SeveralInLists = false;
        Frames(4);
        Ok("status: or only the first", InLine().SequenceEqual([12u]), InLine());
        side.Show("");
        r.Read = usual;
        r.Clear();

        // What keeps tells from arriving is there from the start, and what is picked stays that way.
        Ok(
            "status: those who can't get tells to begin with",
            new uint[] { Statuses.Busy, Statuses.OtherWorld, Statuses.Pvp, Statuses.Disconnected }.All(
                new Configuration().ListIcons.Contains
            )
                && (Name(Statuses.OtherWorld), Name(Statuses.Pvp), Name(Statuses.Disconnected)) == ("Another World", "PvP", "Disconnected")
                && !Statuses.All.Contains((uint)Statuses.InDuty)
                && !Statuses.All.Any(s => Statuses.Name(s) is "Sword for Hire" or "Trial Adventurer")
                && Statuses.In(Statuses.Bit(Statuses.InDuty), [Statuses.Pvp]).Count() == 1
                && StatusLook.Called(Statuses.InDuty) == "PvP"
        );
        var lists = typeof(Configuration)
            .GetFields()
            .Where(f => f.GetValue(new Configuration()) is System.Collections.IList { Count: > 0 })
            .ToList();
        foreach (var f in lists)
        {
            var without = new Configuration();
            ((System.Collections.IList)f.GetValue(without)!).Clear();
            var (again, whole) = (Again(without), Again(Again(new Configuration())));
            int Count(Configuration of) => ((System.Collections.IList)f.GetValue(of)!).Count;
            Ok(
                $"settings: {f.Name} stays as it was after a start",
                Count(again) == 0 && Count(whole) == Count(new Configuration()),
                (Count(again), Count(whole))
            );
        }

        Ok("settings: found lists to look at", lists.Count >= 3, lists.Count);
        static Configuration Again(Configuration from) =>
            Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(Newtonsoft.Json.JsonConvert.SerializeObject(from))!;

        // Each by itself.
        side.Show(SidePanel.Zone);
        foreach (var p in people.Where(p => p.Status != Statuses.Online))
        {
            c.ListIcons = [p.Status];
            Frames(3);
            var shown = people.Where(o => Icons(o.Status).Count > 0).Select(o => o.Status).ToList();
            Ok($"status: only {Statuses.Name(p.Status)}", shown.SequenceEqual([p.Status]), shown);
        }

        c.ListIcons = [];
        Frames(3);
        Ok("status: none at all", people.All(o => Icons(o.Status).Count == 0));
        side.Show("");
        c.ListIcons = [Statuses.Busy, Statuses.Away, Statuses.Posing];

        // The settings have a switch for each.
        SettingsPage("Side tabs", true);
        var (label, said) = (Paint.Find("Iconsinlists")!, Paint.Letters());
        var own = People.SyncOn ? 4 : 2;
        Ok("status: three to begin with", said.Contains($"{3 + own}of{Statuses.All.Count + own}"), said);
        ClickOn(label.Value.X + Draw.Px(180), label.Value.Y + 6);
        Frames(8);
        Shot("99s-status-settings");
        ClickOn(Paint.Find("Busy")!.Value.X + 4, Paint.Find("Busy")!.Value.Y + 6);
        Frames(4);
        Ok("status: busy can be off", c.ListIcons.Order().SequenceEqual([17u, 18u]), c.ListIcons);
        ClickOn(Paint.Find("All")!.Value.X + 4, Paint.Find("All")!.Value.Y + 6);
        Frames(4);
        Ok(
            "status: or all on",
            c.ListIcons.Count == Statuses.All.Count && c.ListIcons.Distinct().Count() == c.ListIcons.Count,
            c.ListIcons
        );
        var friendly = Paint.Find("Friend")!.Value;
        ClickOn(friendly.X + 4, friendly.Y + 6);
        Frames(4);
        Shot("99s-status-settings-own");
        Ok("icons: friends off in lists only", (c.ListFriend, c.FriendIcon) == (false, true), (c.ListFriend, c.FriendIcon));
        ClickOn(Paint.Find("None")!.Value.X + 4, Paint.Find("None")!.Value.Y + 6);
        Frames(4);
        Ok(
            "icons: none takes them all",
            c.ListIcons.Count == 0 && !c.ListFriend && !c.ListCompany && c.FriendIcon && c.CompanyIcon,
            c.ListIcons.Count
        );
        Press(ImGuiKey.Escape);
        plugin.Settings.IsOpen = false;
        (c.ListFriend, c.ListCompany, c.ListSync, c.ListFinder) = (true, true, true, true);
        c.ListIcons = [Statuses.Busy, Statuses.Away, Statuses.Posing];
        Frames(4);
        var older = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>("""{"Version":1,"FriendIcon":false,"SyncIcon":false}""")!;
        older.SplitIcons();
        Ok(
            "icons: what was off stays off in both",
            (older.ListFriend, older.ListSync, older.ListCompany, older.Version) == (false, false, true, 2)
                && new Configuration { FriendIcon = false } is var fresh
                && Split(fresh).ListFriend
        );
        static Configuration Split(Configuration of)
        {
            of.SplitIcons();
            return of;
        }

        // The listing of someone who is recruiting.
        var recruits = GameActions.Recruits;
        foreach (var (now, on) in new[] { (true, true), (true, false), (false, true) })
        {
            (GameActions.Recruits, c.ListingMenu) = ((_, _) => now, on);
            plugin.Window.OpenPlayer("Juno Farrow", here);
            Frames(4);
            if (now && on)
                Shot("99s-status-listing");
            Ok(
                $"status: party listing in the menu, {now} {on}",
                Paint.Letters().Contains("Viewpartylisting") == (now && on),
                Paint.Letters()
            );
            ClickOn(W - 3, 3);
            Frames(4);
        }

        (GameActions.Recruits, c.ListingMenu) = (recruits, true);

        // On names in chat.
        const ulong Gone = 1ul << Statuses.Away;
        List<(string, string, ulong)> away = [("Juno Farrow", here, Gone | (1ul << 27)), ("Sela Marsh", here, 1ul << 22)];
        plugin.Store.Clear();
        plugin.People.Clear();
        plugin.People.ReadStates = () => away;
        plugin.People.Show(c.ChatStatusIcons);
        Say(XivChatType.Say, "Juno Farrow", "back in five");
        Say(XivChatType.Say, "Sela Marsh", "take your time");
        plugin.Window.Open(Convs.Near);
        plugin.People.Refresh();
        plugin.Restyle();
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(8);
        Shot("99s-status-names");
        var chairs = Icons(Statuses.Away);
        Ok("status: a chair on who is away", chairs.Count == 1 && plugin.People.StatesOf("Juno Farrow", here) == Gone, chairs.Count);
        var (named, end) = (Paint.Find("Farrow")!.Value, Paint.Find("back")!.Value);
        Ok(
            "status: after the name and in line with it",
            chairs is [var chair]
                && chair.X > named.X + Draw.Px(30)
                && chair.X < end.X
                && Math.Abs(chair.Y - named.Y - (ImGui.GetTextLineHeight() / 2)) <= Draw.Px(2),
            (named, end, chairs.FirstOrDefault())
        );
        Ok("status: nothing changes while that stays", !Later());
        Ok("status: others only when they're picked for chat", Icons(27).Count == 0 && Icons(22).Count == 0);
        c.SeveralInChat = true;
        Pick(Statuses.Away, 27, 22);
        Shot("99s-status-names-more");
        Ok("status: also several on a name", (Icons(Statuses.Away).Count, Icons(27).Count, Icons(22).Count) == (1, 1, 1));
        var (first, next, letters) = (
            Icons(Statuses.Away)[0],
            Icons(27)[0],
            Paint.Find("Farrow")!.Value.Y + (ImGui.GetTextLineHeight() / 2)
        );
        Ok(
            "status: all of them level",
            first.Y == next.Y && Math.Abs(next.Y - letters) <= Draw.Px(2) && next.X > first.X,
            (first, next, letters)
        );
        c.SeveralInChat = false;
        Pick(Statuses.Away, 27, 22);
        Ok("status: or one on each", (Icons(Statuses.Away).Count, Icons(27).Count, Icons(22).Count) == (1, 0, 1));
        Pick();
        Ok("status: none in chat, and the lists keep theirs", Icons(Statuses.Away).Count == 0 && c.ListIcons.Count == 3);
        // Pointing at a name tells, whatever is on the name.
        away = [("Juno Farrow", here, 1ul << Statuses.Posing)];
        Thread.Sleep(1100);
        var spot = Paint.Find("Farrow")!.Value;
        ImGui.GetIO().AddMousePosEvent(spot.X + 4, spot.Y + 6);
        Frames(6);
        Shot("99s-status-pill");
        Ok(
            "status: on a pill when you point at the name",
            Icons(Statuses.Posing).Count == 1 && Paint.Letters().Contains("Ingrouppose"),
            (Icons(Statuses.Posing).Count, Paint.Letters())
        );
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(4);
        away = [("Juno Farrow", here, Gone)];
        Pick(Statuses.Away);
        Later();
        away = [("Juno Farrow", here, Gone), ("Corin Bly", here, Gone)];
        Ok("status: nor for someone who said nothing", !Later((n, _) => n != "Corin Bly"));
        away = [];
        Ok("status: gone once they're back", Later() && plugin.People.StatesOf("Juno Farrow", here) == 0);
        plugin.Restyle();
        Frames(4);
        Ok("status: also in chat", Icons(Statuses.Away).Count == 0);

        // The game marks everyone in the Novice Network, also those who are far away.
        Ok(
            "novice: the same marks as the game's",
            (Name(27), Name(28), Name(29), Name(30), Name(31), Name(32))
                == ("Mentor", "PvE Mentor", "Trade Mentor", "PvP Mentor", "Returner", "New Adventurer"),
            string.Join("|", Enumerable.Range(27, 6).Select(Name))
        );
        plugin.Store.Clear();
        away = [("Tam Reed", here, 1ul << 27)];
        Say(XivChatType.NoviceNetwork, "Ivy Lockhart", "how do I get there", 63, BitmapFontIcon.NewAdventurer);
        Say(XivChatType.NoviceNetwork, "Corin Bly", "take the ferry", 63, BitmapFontIcon.MentorPvE);
        Say(XivChatType.Say, "Tam Reed", "the ferry is nice");
        Ok(
            "novice: read from the message",
            plugin.Store.Get(Convs.Novice).Select(m => (uint)m.Standing).SequenceEqual([32u, 28u]),
            string.Join("|", plugin.Store.Get(Convs.Novice).Select(m => m.Standing))
        );
        var saved = new Murmur.Store.SavedLine();
        bool Kept(Murmur.Store.ChatMessage m) =>
            saved.Read(System.Text.Encoding.UTF8.GetBytes(Murmur.Store.SavedLine.Write(m))) && saved.Message().Standing == m.Standing;
        Ok("novice: and saved with it", plugin.Store.Get(Convs.Novice).Concat(plugin.Store.Get(Convs.Near)).All(Kept));
        (int Sprout, int Battle, int Near) Marks(string conv)
        {
            plugin.Window.Open(conv);
            Later();
            plugin.Restyle();
            Frames(6);
            return (Icons(32).Count, Icons(28).Count, Icons(27).Count);
        }

        Pick(Statuses.Away);
        Ok("novice: not without picking them", Marks(Convs.Novice) == (0, 0, 0), Marks(Convs.Novice));
        Pick(Statuses.Away, 27, 32);
        Ok("novice: those that are picked", Marks(Convs.Novice) == (1, 0, 0) && Marks(Convs.Near) == (0, 0, 1), Marks(Convs.Near));
        c.NoviceOnly = true;
        Ok("novice: with the option all of them there", Marks(Convs.Novice) == (1, 1, 0), Marks(Convs.Novice));
        Shot("99s-status-novice");
        Ok("novice: and nowhere else", Marks(Convs.Near) == (0, 0, 0), Marks(Convs.Near));
        c.ListIcons = [27, Statuses.Busy];
        Ok(
            "novice: also not in lists",
            StatusLook.Of(Presence.Online, 1ul << 27, c).Count == 0
                && StatusLook.Of(Presence.Busy, 1ul << 27, c).SequenceEqual([(uint)Statuses.Busy])
        );
        c.NoviceOnly = false;
        Ok(
            "novice: nor the older kind of mentor, which is listed once",
            (Statuses.Lasting & (1ul << 11)) != 0 && Statuses.All.Contains(28u) && !Statuses.All.Contains(11u)
        );
        Ok(
            "novice: each mark has its own",
            new[] { 77, 78, 79, 80, 95 }.Select(i => Statuses.Standing((BitmapFontIcon)i)).SequenceEqual([32u, 27u, 28u, 29u, 31u]),
            string.Join("|", new[] { 77, 78, 79, 80, 95 }.Select(i => $"{(BitmapFontIcon)i}"))
        );
        Ok("novice: unless it's off", StatusLook.Of(Presence.Online, 1ul << 27, c).SequenceEqual([27u]));
        c.ListIcons = [Statuses.Busy, Statuses.Away, Statuses.Posing];
        Pick(Statuses.Away);
        away = [];

        (r.Find, r.Ready, r.Ask, r.Read, r.Complete, plugin.Neighbours.Read, plugin.People.ReadStates, Roster.Settles) = was;
        r.Clear();
        plugin.Store.Clear();
        plugin.People.Clear();
        plugin.Window.Open(Convs.Home);
        Frames(3);

        void Look(string where, bool all)
        {
            ImGui.GetIO().AddMousePosEvent(5, 5);
            Frames(6);
            Shot($"99s-status-{where}{(all ? "-all" : "")}");
            foreach (var (name, now, status) in people)
            {
                var expected = StatusLook.Of(now, Statuses.Bit(status), c).FirstOrDefault();
                var y = Paint.Find(name.Split(' ')[0])!.Value.Y;
                var there = people
                    .Where(p => p.Status != 47 && Icons(p.Status).Exists(i => Math.Abs(i.Y - y) < Draw.Px(10)))
                    .Select(p => p.Status);
                Ok(
                    $"status: {Statuses.Name(status)} in {where}, all: {all}",
                    expected == 0 ? !there.Any() : there.SequenceEqual([expected]),
                    there.ToList()
                );
                if (expected != 0)
                    Ok($"status: {Statuses.Name(status)} in words", Tip(name).Contains(StatusLook.Called(expected).Replace(" ", "")));
            }
        }

        void Pick(params uint[] those)
        {
            c.ChatStatusIcons = [.. those];
            plugin.People.Show(c.ChatStatusIcons);
            plugin.People.Refresh();
            plugin.Restyle();
            Frames(6);
        }

        bool Later(Func<string, string, bool>? matters = null)
        {
            typeof(People).GetField("nextStates", Any)!.SetValue(plugin.People, default(DateTime));
            return plugin.People.Refresh(matters);
        }

        string Tip(string name)
        {
            var at = Paint.Find(name.Split(' ')[0])!.Value;
            ImGui.GetIO().AddMousePosEvent(at.X + 6, at.Y + 6);
            Frames(20);
            var said = Paint.Letters();
            ImGui.GetIO().AddMousePosEvent(5, 5);
            Frames(4);
            return said;
        }

        // The middle of each time this icon is on the screen, in any size.
        List<Vector2> Icons(uint status)
        {
            var found = new List<Vector2>();
            var sizes = Enumerable
                .Range(8, 20)
                .Select(px => plugin.EmojiArt.GameIcon(Statuses.Icon(status), px)?.Handle)
                .OfType<ImTextureID>()
                .ToHashSet();
            var data = ImGui.GetDrawData();
            for (var i = 0; i < data.CmdListsCount; i++)
            {
                var list = new ImDrawListPtr(data.CmdLists[i]);
                for (var k = 0; k < list.CmdBuffer.Size; k++)
                {
                    var cmd = list.CmdBuffer[k];
                    if (!sizes.Contains(cmd.TextureId))
                        continue;
                    for (var n = 0; n + 5 < cmd.ElemCount; n += 6)
                    {
                        var (a, b) = (Corner(n), Corner(n + 2));
                        found.Add((a + b) / 2);
                    }

                    Vector2 Corner(int n) => list.VtxBuffer[(int)(cmd.VtxOffset + list.IdxBuffer[(int)cmd.IdxOffset + n])].Pos;
                }
            }

            return found;
        }
    }

    // A line where messages of someone muted would be.
    private void TestMutedLine()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow";
        var (c, here) = (plugin.Config, plugin.HomeWorld);
        plugin.Store.Clear();
        plugin.Window.Open(Convs.Near);
        Say(XivChatType.Say, Juno, "morning all");
        Say(XivChatType.Say, Hale, "first thing");
        Say(XivChatType.Say, Hale, "second thing");
        Say(XivChatType.Say, Juno, "lovely day");
        Say(XivChatType.Say, Juno, "off to the market");
        plugin.Mute(Hale, here, TimeSpan.FromHours(1));
        ImGui.GetIO().AddMousePosEvent(5, 5);
        var page = See();
        Shot("99t-muted-line");
        Ok("muted: a line says how many", page.Contains("2mutedmessages") && !page.Contains("firstthing"), page);
        Ok("muted: between what was said", Row("morning") < Row("muted") && Row("muted") < Row("lovely"));
        Click("muted");
        page = See();
        Shot("99t-muted-open");
        Ok(
            "muted: a click shows them",
            page.Contains("firstthing") && page.Contains("secondthing") && page.Contains("2mutedmessages"),
            page
        );
        Ok("muted: below the line", Row("muted") < Row("first") && Row("second") < Row("lovely"));
        Click("muted");
        page = See();
        Ok("muted: another hides them", !page.Contains("firstthing") && page.Contains("2mutedmessages"), page);
        Say(XivChatType.Say, Hale, "third thing");
        page = See();
        Shot("99t-muted-last");
        Ok("muted: also after the last message", page.Contains("1mutedmessage") && !page.Contains("third"), page);
        Say(XivChatType.Say, Hale, "fourth thing");
        page = See();
        Ok("muted: which counts on", Paint.FindAll("2").Count >= 2 && !page.Contains("1mutedmessage"), page);
        Say(XivChatType.Say, Juno, "anyway");
        page = See();
        Ok("muted: until someone else says something", Row("anyway") > Row("muted", true), page);
        Click("muted", true);
        Shot("99t-muted-second");
        Ok("muted: each by itself", See() is var one && one.Contains("fourththing") && !one.Contains("firstthing"), See());
        Click("muted", true);
        Say(XivChatType.Say, Hale, "fifth thing");
        See();
        Click("muted", true);
        Say(XivChatType.Say, Hale, "sixth thing");
        page = See();
        Ok(
            "muted: opened ones go on with new messages",
            page.Contains("fifththing") && page.Contains("sixththing") && page.Contains("2mutedmessages"),
            page
        );
        Ok("muted: none of it counts as unread", plugin.Store.Unread(Convs.Near) == 0);

        // Only people, and not where it was asked for.
        c.MutedLine = false;
        plugin.Save();
        page = See();
        Ok(
            "muted: no line when it's off",
            !page.Contains("mutedmessage") && !page.Contains("fifththing") && !page.Contains("firstthing"),
            page
        );
        c.MutedLine = true;
        plugin.Save();
        plugin.Store.Clear();
        Say(XivChatType.Say, Hale, "all alone");
        page = See();
        Shot("99t-muted-only");
        Ok("muted: also with nothing else there", page.Contains("1mutedmessage") && !page.Contains("alone"), page);
        Click("muted");
        Ok("muted: which opens too", See().Contains("allalone"));
        plugin.Unmute(Hale, here);
        page = See();
        Ok("muted: nothing left of it after unmuting", page.Contains("allalone") && !page.Contains("mutedmessage"), page);
        plugin.Store.Clear();
        Frames(3);

        string See()
        {
            Frames(6);
            return Paint.Letters().Replace("\n", " ");
        }

        Vector2 Where(string word, bool last) => last ? Paint.FindAll(word).MaxBy(p => p.Y) : Paint.FindAll(word).MinBy(p => p.Y);

        float Row(string word, bool last = false) => Where(word, last).Y;

        void Click(string word, bool last = false)
        {
            var at = Where(word, last);
            ClickOn(at.X + 4, at.Y + 4);
            Frames(4);
            ImGui.GetIO().AddMousePosEvent(5, 5);
        }
    }
}
