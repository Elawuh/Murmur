using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestOnlineList()
    {
        var (c, r, side, here) = (plugin.Config, plugin.Roster, plugin.Side, plugin.HomeWorld);
        var was = (r.Find, r.Ready, r.Ask, r.Read, Travel.Here, Roster.Settles, Roster.GivesUp, Roster.Between);
        var (complete, pressed, offline) = (r.Complete, Roster.Pressed, c.ShowOffline);
        var order = c.SideOrder.ToList();
        (Roster.Settles, Roster.GivesUp, Roster.Between) = (TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(0.1));
        Travel.Here = () => here;
        List<string> asked = [],
            groups = [Convs.Company, "ls1", "cw1"];
        var (ready, answers) = (true, true);
        var lists = new Dictionary<string, List<RosterList.Entry>>
        {
            [Roster.Friends] =
            [
                new("Sela Marsh", here, Presence.Online, "Old Gridania"),
                new("Juno Farrow", "Kujata", Presence.Away, "Limsa Lominsa Lower Decks, Kujata"),
                new("Tam Reed", here, Presence.Offline, ""),
                new("Nell Ashby", "", Presence.Offline, ""),
                new("", "", Presence.Offline, ""),
            ],
            [Convs.Company] = [new("Hazel Frost", here, Presence.Online, "Mist"), new(plugin.PlayerName, here, Presence.Online, "Mist")],
            ["ls1"] = [new("Corin Bly", here, Presence.Offline, "")],
            ["cw1"] = [new("Miri Ashdown", "Kujata", Presence.Online, "The Goblet")],
        };
        r.Find = () => groups;
        r.Ready = _ => ready;
        r.Ask = id =>
        {
            asked.Add(id);
            return answers;
        };
        r.Read = id => answers ? lists[id] : [];
        r.Clear();
        c.OnlineOpen = [Roster.Friends];

        void Pass(double seconds)
        {
            for (var until = DateTime.Now.AddSeconds(seconds); DateTime.Now < until; Thread.Sleep(15))
                Frames(1);
        }
        void Until(Func<bool> done)
        {
            for (var until = DateTime.Now.AddSeconds(9); DateTime.Now < until && !done(); )
                Pass(0.1);
        }
        string See()
        {
            Frames(3);
            return Paint.Letters().Replace("\n", " ");
        }
        void Press(string what)
        {
            var at = Paint.Find(what)!.Value;
            ClickOn(at.X + 6, at.Y + 6);
            Frames(3);
        }
        string Asked()
        {
            var all = string.Join(",", asked);
            asked.Clear();
            return all;
        }

        side.Show("");
        plugin.Window.Open(Convs.Home);
        Pass(0.5);
        Ok("online: nothing is asked for while it's closed", Asked() == "");
        side.Show(SidePanel.Online);
        var page = See();
        Shot("99k-online-first");
        Ok("online: says that it's looking", page.Contains("FriendsLooking"), page);
        Pass(1.8);
        page = See();
        Shot("99l-online");
        Ok("online: the open one is asked for first", asked is [Roster.Friends, ..], string.Join(",", asked));
        Until(() => r.Of("cw1") is not null);
        Ok("online: then the others, once each", string.Join(",", asked) == "friends,fc,ls1,cw1", Asked());
        asked.Clear();
        page = See();
        Shot("99l2-online-numbers");
        Ok(
            "online: a number next to each, also when it's 0",
            page.Contains("Friends2") && page.Contains("FreeCompany1") && page.Contains("Linkshell10") && page.Contains("LS11"),
            page
        );
        Ok(
            "online: friends who are on, by name",
            r.Of(Roster.Friends)!.Online.Select(m => m.Name).SequenceEqual(["Juno Farrow", "Sela Marsh"])
                && page.Contains("SelaMarsh")
                && page.Contains("JunoFarrow")
                && !page.Contains("TamReed"),
            page
        );
        Ok("online: and where they are", page.Contains("OldGridania"), page);
        Ok("online: nothing about those on another data center", !page.Contains("datacenter") && !page.Contains("NellAshby"), page);
        Ok("online: the rest is listed", Names.Of("ls1").Length > 0 && page.Contains(Names.Of("ls1").Replace(" ", "")), page);

        // The button left of refresh.
        void Offline()
        {
            var title = Paint.Find("Online")!.Value;
            ClickOn(title.X + c.SideWidth - 69, title.Y + 7);
            Frames(3);
        }
        Offline();
        page = See();
        Shot("99l3-online-offline");
        Ok(
            "online: a click shows those who are offline too, after the rest",
            c.ShowOffline && page.IndexOf("TamReed") > page.IndexOf("SelaMarsh") && page.Contains("Friends2") && page.Contains("NellAshby"),
            page
        );
        Ok("online: without asking again", Asked() == "");
        Offline();
        page = See();
        Ok("online: and another hides them", !c.ShowOffline && !page.Contains("TamReed"), page);

        // What was there stays until the new answer is complete.
        bool? done = false;
        (Roster.Pressed, r.Complete) = (default, _ => done);
        lists[Roster.Friends][2] = new("Tam Reed", here, Presence.Online, "Mist");
        r.Want(Roster.Friends, true);
        Pass(0.6);
        page = See();
        Shot("99l4-online-fetching");
        Ok(
            "online: the last list stays while it's asked for again",
            r.Waits(Roster.Friends) && page.Contains("SelaMarsh") && page.Contains("Friends2") && !page.Contains("TamReed"),
            page
        );
        done = true;
        Pass(0.3);
        page = See();
        Ok("online: the new one is there as soon as it's complete", !r.Waits(Roster.Friends) && page.Contains("TamReed"), page);
        done = false;
        r.Want(Roster.Friends, true);
        Until(() => !r.Waits(Roster.Friends));
        page = See();
        Ok(
            "online: without an answer it says so, above the last list",
            page.Contains("Unabletoretrieve") && page.Contains("SelaMarsh"),
            page
        );
        (r.Complete, Roster.Pressed) = (_ => null, pressed);
        lists[Roster.Friends][2] = new("Tam Reed", here, Presence.Offline, "");
        r.Clear();
        Until(() => r.Of(Convs.Company) is not null);
        Ok("online: members appear while more are still coming", r.Waits(Convs.Company));
        Until(() => r.Of("cw1") is not null);
        asked.Clear();

        Press("FreeCompany");
        Pass(1.2);
        page = See();
        Shot("99m-online-company");
        Ok("online: opening another shows who it was", Asked() == "" && page.Contains("HazelFrost"), page);
        Ok("online: without yourself", r.Of(Convs.Company)!.Online.Count == 1 && !page.Contains(plugin.PlayerName.Replace(" ", "")));
        Press("Friends");
        page = See();
        Ok("online: folded again", !page.Contains("SelaMarsh") && page.Contains("HazelFrost") && c.OnlineOpen is [Convs.Company], page);
        Press("Friends");
        Pass(0.5);
        Ok("online: not asked again so soon", Asked() == "");

        r.Clear();
        c.OnlineOpen = ["ls1", "cw1"];
        Until(() => r.Of("cw1") is not null);
        page = See();
        Shot("99n-online-shells");
        Ok("online: nobody in one of them", page.Contains("Nobodyonline") && page.Contains("MiriAshdown"), page);

        // From here on it's about one of them. Friends always answer.
        groups = ["cw1"];
        var broken = false;
        r.Ask = id =>
        {
            if (id == Roster.Friends)
                return true;
            asked.Add(id);
            return broken ? throw new InvalidOperationException("on purpose") : answers;
        };
        r.Read = id => answers || id == Roster.Friends ? [.. lists[id]] : [];
        void Again()
        {
            r.Clear();
            asked.Clear();
        }

        answers = false;
        c.OnlineOpen = ["cw1"];
        Again();
        Until(() => r.Failed("cw1") && r.Of(Roster.Friends) is not null);
        Pass(0.5);
        page = See();
        Shot("99o-online-failed");
        Ok("online: says when it can't", page.Contains("Unabletoretrieve") && page.Contains("Friends2"), page);
        Ok("online: and doesn't keep asking", string.Join(",", asked) == "cw1", Asked());
        answers = true;
        r.Want("cw1", true);
        Until(() => r.Of("cw1") is not null);
        Ok("online: until you ask again", See().Contains("MiriAshdown"), Paint.Letters());

        broken = true;
        Again();
        Until(() => r.Failed("cw1"));
        Pass(1.5);
        Ok("online: an error is not tried over and over", string.Join(",", asked) == "cw1", Asked());
        broken = false;

        // Away from home the game has neither of them.
        groups = [Convs.Company, "ls1", "cw1"];
        Again();
        Until(() => r.Of("cw1") is not null);
        groups = ["cw1"];
        Travel.Here = () => "Kujata";
        Pass(2.2);
        page = See();
        Ok("online: those from home stay while away", r.Groups() is [Roster.Friends, Convs.Company, "ls1", "cw1"], page);
        Again();
        Pass(0.3);
        page = See();
        Shot("99p-online-away");
        Ok("online: or only what works there", r.Groups() is [Roster.Friends, "cw1"] && !page.Contains("FreeCompany"), page);
        Travel.Here = () => here;

        // The game's own window is open.
        ready = false;
        Again();
        Pass(0.5);
        Ok("online: waits while the game's window is open", asked.Count == 0 && r.Waits("cw1"));
        ready = true;
        Until(() => asked.Count > 0);
        ready = false;
        Pass(0.4);
        ready = true;
        Until(() => r.Of("cw1") is not null);
        Ok("online: and asks again if it was opened meanwhile", string.Join(",", asked) == "cw1,cw1", Asked());

        // The game's friend list was opened, and someone has left for another data center since.
        var (window, fresh) = (r.FriendsOpen, Roster.Fresh);
        c.OnlineOpen = [Roster.Friends];
        bool? whole = true;
        r.Complete = id => id == Roster.Friends ? whole : null;
        ImGui.GetIO().AddMousePosEvent(-1, -1);
        Until(() => See().Contains("SelaMarsh"));
        asked.Clear();
        (ready, r.FriendsOpen, Roster.Pressed) = (false, () => true, default);
        r.Want(Roster.Friends, true);
        whole = false;
        lists[Roster.Friends][0] = new("Sela Marsh", here, Presence.Offline, "");
        Pass(1.3);
        page = See();
        Ok("online: half an answer for the game's window is not used", page.Contains("SelaMarsh"), page);
        whole = true;
        Pass(1.3);
        page = See();
        Ok("online: what its window got is used", !page.Contains("SelaMarsh") && page.Contains("Friends1"), page);
        Ok("online: so nothing is left to ask for", !r.Waits(Roster.Friends) && asked.Count == 0, Asked());
        (ready, r.FriendsOpen) = (true, () => false);
        lists[Roster.Friends][0] = new("Sela Marsh", here, Presence.Online, "Old Gridania");
        Pass(1.3);
        Ok("online: also when something else asked", See().Contains("SelaMarsh") && asked.Count == 0, Paint.Letters());

        // The pointer comes back to a list that is no longer new.
        List<string> wanted = [];
        r.Ask = id =>
        {
            wanted.Add(id);
            return true;
        };
        var spot = Paint.Find("Sela")!.Value;
        ImGui.GetIO().AddMousePosEvent(spot.X, spot.Y + 4);
        Pass(0.5);
        Ok("online: pointing at a new list asks for nothing", wanted.Count == 0, string.Join(",", wanted));
        ImGui.GetIO().AddMousePosEvent(-1, -1);
        Frames(3);
        Roster.Fresh = default;
        Pass(0.5);
        Ok("online: nor does an old one by itself", wanted.Count == 0, string.Join(",", wanted));
        ImGui.GetIO().AddMousePosEvent(spot.X, spot.Y + 4);
        Pass(1);
        Ok("online: coming back to an old one does, once", string.Join(",", wanted) == "friends", string.Join(",", wanted));
        ImGui.GetIO().AddMousePosEvent(-1, -1);
        (r.FriendsOpen, Roster.Fresh, Roster.Pressed, r.Complete) = (window, fresh, pressed, _ => null);
        r.Ask = id =>
        {
            asked.Add(id);
            return true;
        };
        c.OnlineOpen = ["cw1"];

        // A big one costs little, as only what can be seen is drawn.
        lists["cw1"] =
        [
            .. Enumerable
                .Range(0, 200)
                .Select(i => new RosterList.Entry(
                    $"Extra {(char)('A' + (i / 26))}{(char)('a' + (i % 26))}",
                    here,
                    Presence.Online,
                    "Mist"
                )),
        ];
        double Frame()
        {
            List<double> all = [];
            for (var i = 0; i < 120; i++)
            {
                var from = System.Diagnostics.Stopwatch.GetTimestamp();
                Frames(1);
                all.Add(System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMilliseconds);
            }
            return all.Order().ElementAt(60);
        }
        Again();
        Until(() => r.Of("cw1") is { Online.Count: 200 });
        Shot("99q-online-many");
        var full = Frame();
        c.OnlineOpen = [];
        var folded = Frame();
        Console.WriteLine($"window checks: 200 online take {full - folded:0.000} ms a frame");
        Ok("online: 200 people don't slow it down", full - folded < 1, (full, folded));
        lists["cw1"] = [new("Miri Ashdown", "Kujata", Presence.Online, "The Goblet")];

        lists["ls2"] = lists["ls3"] = lists["ls1"];
        groups = ["ls1", "ls2", "ls3", "cw1"];
        Again();
        Until(() => asked.Count > 0);
        r.First("cw1");
        Until(() => asked.Count > 1);
        Ok("online: one that you open goes before the rest", asked[1] == "cw1", Asked());

        side.Show("");
        c.OnlineTab = false;
        Frames(3);
        Ok("online: the tab can be off", !side.Has(SidePanel.Online));
        c.OnlineTab = true;
        c.OnlineOpen = [Roster.Friends];
        (r.Find, r.Ready, r.Ask, r.Read, Travel.Here, Roster.Settles, Roster.GivesUp, Roster.Between) = was;
        (r.Complete, Roster.Pressed, c.ShowOffline) = (complete, pressed, offline);
        c.SideOrder = order;
        r.Clear();
    }
}
