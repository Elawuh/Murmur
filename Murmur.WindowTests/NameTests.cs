using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestNames()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Corin = "Corin Bly",
            Sela = "Sela Marsh",
            Miri = "Miri Ashdown";
        var (w, config, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        static HashSet<uint> Seen()
        {
            var all = new HashSet<uint>();
            var dd = ImGui.GetDrawData();
            for (var n = 0; n < dd.CmdListsCount; n++)
            for (var i = 0; i < dd.CmdLists[n]->VtxBuffer.Size; i++)
                all.Add(dd.CmdLists[n]->VtxBuffer.Data[i].Col & 0xFFFFFF);
            return all;
        }

        plugin.Previews.Drop(_ => true);
        plugin.Store.Clear();
        plugin.People.Clear();
        config.PeopleColours.Clear();
        plugin.People.ReadFriends = () => [(Juno, here)];
        plugin.People.Refresh();
        w.Open(Convs.Near);
        string[] who = [Hale, Juno, Corin, Sela, Miri];
        foreach (var n in who)
            Say(XivChatType.Say, n, "a night like this");
        for (var i = 0; i < 40; i++)
        {
            Frames(1);
            Thread.Sleep(10);
        }
        var plain = plugin.Theme.NamePaint(Hale);
        Ok("styles: nothing unless asked for", plain.Plain && plain.Colour == plugin.Theme.NameColour(Hale));
        NameLook Look(bool glow, bool gradient, bool moves = false, uint light = 0, uint to = 0) =>
            new()
            {
                Glow = glow,
                Gradient = gradient,
                Moves = moves,
                GlowColour = light,
                To = to,
            };
        void Give(string n, NameLook? l)
        {
            if (l is null)
                config.PeopleLooks.Remove($"{n}@{here}");
            else
                config.PeopleLooks[$"{n}@{here}"] = l;
            plugin.Restyle();
            Frames(3);
        }
        Give(Hale, Look(false, true));
        var before = Paint.Letters();
        var p = plugin.Theme.NamePaint(Hale);
        var seen = Seen();
        Ok(
            "styles: a gradient has both its ends and more between",
            seen.Contains(p.Colour & 0xFFFFFF) && seen.Contains(p.To & 0xFFFFFF) && !seen.Contains(p.Ink & 0xFFFFFF),
            $"{p}"
        );
        Ok("styles: and only on that name", plugin.Theme.NamePaint(Juno).Plain);
        Ok("styles: the letters stay as they were", before.Contains("HaleWinter") && before.Contains("JunoFarrow"));
        Give(Juno, Look(true, false));
        Give(Corin, Look(true, true));
        Give(Sela, Look(true, false, false, 0xFF2030FF));
        Shot("80-styles");
        var g = plugin.Theme.NamePaint(Juno);
        Ok(
            "styles: glow is drawn, and no search colour is left behind",
            Seen().Contains(g.Glow & 0xFFFFFF) && !Seen().Contains(g.Edge & 0xFFFFFF) && !Seen().Contains(g.Ink & 0xFFFFFF),
            $"{g}"
        );
        foreach (var theme in new[] { "Smoke", "Paper" })
        {
            config.Theme = theme;
            plugin.Restyle();
            Frames(4);
            Shot("80-styles-" + theme);
        }
        config.Theme = "Plum";
        plugin.Restyle();
        Give(Hale, Look(false, true, true));
        var one = Seen();
        Thread.Sleep(400);
        Frames(2);
        var two = Seen();
        Ok("styles: moving names change by themselves", !one.SetEquals(two));
        plugin.HideNames(true);
        Frames(3);
        Ok("styles: hidden names are plain bars", plugin.Theme.NamePaint(Hale).Plain && !Paint.Letters().Contains("Hale"));
        plugin.HideNames(false);
        Frames(3);
        config.PeopleLooks.Clear();
        config.EveryName = Look(true, true);
        plugin.Restyle();
        Frames(4);
        Shot("81-everyone");
        Give(Miri, new NameLook());
        Ok("styles: one person can be left out", plugin.Theme.NamePaint(Miri).Plain && !plugin.Theme.NamePaint(Hale).Plain);
        var t = plugin.Theme;
        Ok(
            "styles: the second colour is never the same or close",
            t.NameSet.All(c => NameArt.Partner(t, c) != c)
                && Theme.Get("Paper").NameSet.All(c => NameArt.Partner(Theme.Get("Paper"), c) != c)
        );
        uint? drawn = null;
        config.EveryName = new NameLook();
        config.PeopleLooks.Clear();
        plugin.Restyle();
        Frames(2);
        ImGui.GetIO().AddMousePosEvent(800, 20);
        w.OpenPlayer(Hale, here);
        Frames(5);
        Inside("More");
        var at = LineOf("Namecolour");
        ClickOn(at.X + 6, at.Y + 9);
        Frames(20);
        at = LineOf("Gradient");
        ClickOn(at.X - 12, at.Y + 9);
        Frames(6);
        at = LineOf("Glow");
        ClickOn(at.X - 12, at.Y + 9);
        Frames(6);
        Shot("82-menu");
        Ok(
            "styles: ticking them in the menu does it",
            config.PeopleLooks.TryGetValue($"{Hale}@{here}", out var l) && l is { Glow: true, Gradient: true },
            string.Join(",", config.PeopleLooks.Keys)
        );
        at = LineOf("Backtoautomatic");
        ClickOn(at.X + 6, at.Y + 9);
        Frames(6);
        Ok("styles: and back again", config.PeopleLooks.Count == 0 && drawn is null);
        ClickOn(700, 480);
        Frames(4);

        (string Name, float Far)[] near = [(Sela, 2), (Hale, 5), (Corin, 14), (Juno, 22), (Miri, 31)];
        plugin.Neighbours.Read = () => near.Select(n => new Neighbours.Person(n.Name, here, n.Far));
        for (var until = DateTime.Now.AddSeconds(1.1); DateTime.Now < until; )
            Frames(1);
        plugin.Side.Show("zone");
        Frames(4);
        string Panel()
        {
            Frames(2);
            var s = Paint.Letters();
            var i = s.IndexOf("Aroundyou", StringComparison.Ordinal);
            return i < 0 ? s : s[i..];
        }
        string Order()
        {
            Frames(2);
            var s = Paint.Letters().Split('\n').First(s => s.Contains("31y"));
            return string.Join(",", near.Select(n => n.Name.Split(' ')[0]).OrderBy(n => s.LastIndexOf(n, StringComparison.Ordinal)));
        }
        Ok(
            "list: friends first, the rest by distance",
            Order() == "Juno,Sela,Hale,Corin,Miri" && Panel().Contains("Everyoneelse"),
            Order()
        );
        config.FriendsFirst = false;
        Ok("list: or just by distance", Order() == "Sela,Hale,Corin,Juno,Miri" && !Panel().Contains("Everyoneelse"), Order());
        config.FriendsFirst = true;
        Frames(3);
        Shot("83-friends-first");
        var right = w.At.X + w.Width + 27 + 200 - 17;
        ClickOn(right, w.At.Y + 14);
        Frames(4);
        Type("wint");
        Frames(3);
        Shot("84-find");
        string List()
        {
            Frames(2);
            return Paint.Letters().Split('\n').First(s => s.Contains("5y") || s.Contains("Nobody"));
        }
        Ok(
            "list: finding someone",
            Paint
                .Letters()
                .Split('\n')
                .Any(s => s.Contains("HaleWinter5y") || (s.Contains("HaleWinter") && s.Contains("5y") && !s.Contains("31y"))),
            Paint.Letters()
        );
        Type("zzz");
        Frames(3);
        Ok("list: or nobody", List().Contains("Nobodybythatname"), List());
        ClickOn(right, w.At.Y + 14);
        Frames(3);
        Ok("list: closing it brings everyone back", Panel().Contains("31y"));

        // The test before this one leaves its own, and whoever is pointed at by that would be kept.
        plugin.Moodles.Clock = () => DateTime.UtcNow;

        void Pick(string what)
        {
            ClickOn(right - 20, w.At.Y + 14);
            Frames(4);
            Shot("84-sort");
            var line = Paint.FindLowest(what) ?? new System.Numerics.Vector2(5, 5);
            ClickOn(line.X + 6, line.Y + 6);
            Frames(4);
        }

        Pick("Name");
        Ok("list: sorted by name", config.AroundSort == AroundSort.Name && Order() == "Juno,Corin,Hale,Miri,Sela", Order());
        Pick("Friendsandpairsfirst");
        Ok("list: the menu can stop putting friends first", !config.FriendsFirst && Order() == "Corin,Hale,Juno,Miri,Sela", Order());
        near = [.. near.Where(n => n.Name != Corin)];
        for (var until = DateTime.Now.AddSeconds(0.6); DateTime.Now < until; )
            Frames(1);
        near = [.. near, (Corin, 40)];
        for (var until = DateTime.Now.AddSeconds(0.6); DateTime.Now < until; )
            Frames(1);
        Pick("Newest");
        Ok("list: whoever came last is on top", config.AroundSort == AroundSort.Newest && Order() == "Corin,Sela,Hale,Juno,Miri", Order());
        Pick("Nearest");
        Ok("list: and by distance again", config.AroundSort == AroundSort.Distance && Order() == "Sela,Hale,Juno,Miri,Corin", Order());
        config.FriendsFirst = true;
        Frames(3);

        var asked = new List<nint>();
        plugin.Moodles.Running = () => true;
        plugin.Moodles.ReadNearby = () => near.Select((n, i) => ((nint)(i + 1), n.Name, here));
        plugin.Moodles.Ask = a =>
        {
            asked.Add(a);
            return a == 2
                ? [(1, Guid.NewGuid(), 210201, "Walk-up friendly", "Say hi", "", -1, 0, 1, 1, 0, Guid.Empty, 0, "", "", true)]
                : [];
        };
        plugin.Side.Show("");
        ImGui.GetIO().AddMousePosEvent(800, 20);
        for (var i = 0; i < 12; i++)
        {
            Frames(1);
            Thread.Sleep(100);
        }
        asked.Clear();
        Frames(3);
        Ok("moodles: nothing is asked with nobody pointed at", asked.Count == 0);
        at = LineOf("HaleWinter");
        ImGui.GetIO().AddMousePosEvent(at.X + 20, at.Y + 9);
        Frames(5);
        Shot("85-hover");
        Ok(
            "moodles: pointing at a name in chat asks about just that person",
            asked is [2] && Paint.Letters().Contains("Walk-upfriendly"),
            string.Join(",", asked)
        );
        plugin.Watchers.Read = _ => [(Hale, here)];
        plugin.Side.Show("looking");
        ImGui.GetIO().AddMousePosEvent(800, 20);
        for (var i = 0; i < 8; i++)
        {
            Frames(1);
            Thread.Sleep(100);
        }
        Shot("86-looking");
        Ok("moodles: in the other list too", plugin.Moodles.Of(Hale, here).Count == 1 && asked.Count > 1);
        plugin.Side.Show("");
        plugin.Watchers.Read = _ => [];
        plugin.Neighbours.Read = () => [];
        plugin.Moodles.ReadNearby = () => [];
        Frames(3);
        plugin.Settings.IsOpen = true;
        Frames(4);
        SettingsPage("Names");
        Shot("87-settings");
        plugin.Settings.IsOpen = false;
        Frames(2);

        ImGui.GetIO().AddMousePosEvent(800, 20);
        Frames(2);
        w.OpenPlayer(Juno, here);
        Frames(5);
        Inside("More");
        at = LineOf("Samepersonas");
        ClickOn(at.X + 6, at.Y + 9);
        Frames(20);
        at = LineOf("NameSurname@World");
        ClickOn(at.X + 40, at.Y + 9);
        Frames(3);
        Type("hale winter@nowhere");
        Press(ImGuiKey.Enter);
        Frames(4);
        Ok("alts: a slip is said so", config.Alts.Count == 0 && Paint.Letters().Contains("Needsbothnames"), Paint.Letters());
        Press(ImGuiKey.End);
        Press(ImGuiKey.Backspace, 20);
        Type("hale winter@" + here.ToLowerInvariant());
        Press(ImGuiKey.Enter);
        Frames(4);
        Shot("88b-alts-typed");
        Ok(
            "alts: typing one links them",
            config.Alts is [{ Who: var typed }] && typed.SequenceEqual([$"{Hale}@{here}", $"{Juno}@{here}"]),
            string.Join("|", config.Alts.SelectMany(a => a.Who))
        );
        at = LineOf("SelaMarsh");
        at = Paint.Find("SelaMarsh")!.Value;
        ClickOn(at.X + 6, at.Y + 9);
        Frames(4);
        Ok("alts: picking one links them too", config.Alts is [{ Who.Count: 3 }], string.Join("|", config.Alts.SelectMany(a => a.Who)));
        at = Paint.Find("Unlink")!.Value;
        ClickOn(at.X + 6, at.Y + 9);
        Frames(4);
        Ok(
            "alts: unlinking the main one leaves the rest",
            config.Alts is [{ Who: var left }] && left.SequenceEqual([$"{Juno}@{here}", $"{Sela}@{here}"]),
            string.Join("|", config.Alts.SelectMany(a => a.Who))
        );
        config.Alts.Clear();
        plugin.Alts.Unlink("");
        plugin.Restyle();
        Frames(3);
        Shot("88-alts-pick");
        string Menu() => Paint.Letters().Split('\n').Last(s => s.Contains("orpick") || s.Contains("Needsboth"));
        Ok("alts: people to pick from, but not themselves", Menu().Contains("HaleWinter") && !Menu().Contains("JunoFarrow"), Menu());

        // Those with exactly the same name come first.
        Ok("alts: nobody has the same name", !Menu().Contains("Samename"), Menu());
        var friendsBefore = plugin.People.ReadFriends;
        plugin.People.ReadFriends = () => [.. friendsBefore(), ("Juno Marsh", here), ("Ivy Farrow", here), ("Juno Farrow", "Siren")];
        plugin.People.Refresh();
        Frames(4);
        Shot("88c-alts-alike");
        int Place(string name) => Menu().IndexOf(name, StringComparison.Ordinal);
        Ok(
            "alts: the same name first, and nobody with half of it",
            Place("Samename") is >= 0 and var same
                && Place("JunoFarrow,Siren") > same
                && Place("Recent") > Place("JunoFarrow,Siren")
                && Place("HaleWinter") > Place("Recent")
                && Place("IvyFarrow") < 0
                && Place("JunoMarsh") < 0,
            Menu()
        );
        at = LineOf("NameSurname@World");
        ClickOn(at.X + 40, at.Y + 9);
        Frames(3);
        Type("juno");
        Frames(4);
        Ok("alts: typing narrows them down", Menu().Contains("JunoFarrow,Siren") && !Menu().Contains("HaleWinter"), Menu());
        at = Paint.Find("JunoFarrow,Siren")!.Value;
        ClickOn(at.X + 6, at.Y + 9);
        Frames(4);
        Ok("alts: picking that one links them", config.Alts is [{ Who.Count: 2 }], string.Join("|", config.Alts.SelectMany(a => a.Who)));
        config.Alts.Clear();
        plugin.Alts.Unlink("");
        plugin.People.ReadFriends = friendsBefore;
        plugin.People.Clear();
        plugin.People.Refresh();
        plugin.Restyle();
        Frames(3);
        plugin.Alts.Link((Juno, here), (Hale, here));
        plugin.Alts.Link((Juno, here), (Corin, here));
        plugin.Restyle();
        plugin.Save();
        Frames(4);
        Shot("89-alts-linked");
        Ok(
            "alts: the menu lists them",
            Menu().Contains("HaleWinter,") && Menu().Contains("CorinBly,") && Menu().Contains("Unlink"),
            Menu()
        );
        ClickOn(700, 480);
        Frames(4);
        ImGui.GetIO().AddMousePosEvent(800, 20);
        Frames(3);
        Shot("90-alts-chat");
        Ok(
            "alts: one colour, and it says whose",
            plugin.Theme.NameColour(Juno) == plugin.Theme.NameColour(Hale)
                && plugin.Theme.NameColour(Corin) == plugin.Theme.NameColour(Hale)
                && plugin.Theme.NameColour(Sela) != plugin.Theme.NameColour(Hale)
                && Paint.Letters().Contains("JunoFarrow(Hale)")
                && !Paint.Letters().Contains("HaleWinter("),
            Paint.Letters()
        );
        Ok(
            "alts: pointing says so too",
            plugin.About(Hale, here).Also.SequenceEqual([$"{Juno}, {here}", $"{Corin}, {here}"]),
            string.Join("|", plugin.About(Hale, here).Also)
        );
        w.ShowOnly(Corin, here);
        Frames(3);
        Ok(
            "alts: show only shows all of them",
            Paint.Letters().Contains("JunoFarrow") && Paint.Letters().Contains("HaleWinter") && !Paint.Letters().Contains("SelaMarsh"),
            Paint.Letters()
        );
        w.Open(Convs.Near);
        plugin.Mute(Juno, here, TimeSpan.FromHours(1));
        Frames(3);
        Ok(
            "alts: muting one mutes all",
            plugin.Mutes.All.Count == 3 && !Paint.Letters().Contains("HaleWinter") && Paint.Letters().Contains("SelaMarsh")
        );
        plugin.Unmute(Hale, here);
        Ok("alts: and back", plugin.Mutes.All.Count == 0);
        plugin.HideNames(true);
        Frames(3);
        Ok(
            "alts: hidden names give nothing away",
            !Paint.Letters().Contains("(Hale)") && !string.Join("|", plugin.About(Hale, here).Also).Contains("Juno")
        );
        plugin.HideNames(false);
        config.Alts.Clear();
        plugin.Alts.Unlink("");
        plugin.Alts.Link((Hale, here), (Hale, "Omega"));
        Ok(
            "alts: only the world for the same name",
            plugin.About(Hale, here).Also is ["on Omega"] && plugin.About(Hale, "Omega").Also.Single() == "on " + here,
            string.Join("|", plugin.About(Hale, here).Also)
        );
        plugin.Restyle();
        Frames(3);
        var named = Paint.Find("Winter") ?? new System.Numerics.Vector2(5, 5);
        ImGui.GetIO().AddMousePosEvent(named.X + 4, named.Y + 6);
        Frames(6);
        Shot("90b-alts-same-name");
        Ok("alts: on the card as well", Paint.Letters().Contains("AlsoonOmega"), Paint.Letters());
        ImGui.GetIO().AddMousePosEvent(800, 20);
        Frames(3);
        config.Alts.Clear();
        plugin.Alts.Unlink("");
        plugin.Restyle();
        Frames(3);
    }
}
