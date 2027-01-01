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
                new("Sela Marsh", here, Presence.Online, "Old Gridania", false),
                new("Juno Farrow", "Kujata", Presence.Away, "Limsa Lominsa Lower Decks, Kujata", false),
                new("Tam Reed", here, Presence.Offline, "", false),
                new("Nell Ashby", "", Presence.Offline, "", true),
                new("", "", Presence.Offline, "", true),
            ],
            [Convs.Company] =
            [
                new("Hazel Frost", here, Presence.Online, "Mist", false),
                new(plugin.PlayerName, here, Presence.Online, "Mist", false),
            ],
            ["ls1"] = [new("Corin Bly", here, Presence.Offline, "", false)],
            ["cw1"] = [new("Miri Ashdown", "Kujata", Presence.Online, "The Goblet", false)],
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
        Ok("online: others are on another data center", page.Contains("2onanotherdatacenter") && !page.Contains("NellAshby"), page);
        Ok("online: the rest is listed", Names.Of("ls1").Length > 0 && page.Contains(Names.Of("ls1").Replace(" ", "")), page);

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
        r.Read = id => answers || id == Roster.Friends ? lists[id] : [];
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
        Ok("online: or it says that they aren't there", page.Contains("NoFCorlinkshellshere") && !page.Contains("FreeCompany"), page);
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

        // A big one costs little, as only what can be seen is drawn.
        lists["cw1"] =
        [
            .. Enumerable
                .Range(0, 200)
                .Select(i => new RosterList.Entry(
                    $"Extra {(char)('A' + (i / 26))}{(char)('a' + (i % 26))}",
                    here,
                    Presence.Online,
                    "Mist",
                    false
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
        lists["cw1"] = [new("Miri Ashdown", "Kujata", Presence.Online, "The Goblet", false)];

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
        c.SideOrder = order;
        r.Clear();
    }
}
