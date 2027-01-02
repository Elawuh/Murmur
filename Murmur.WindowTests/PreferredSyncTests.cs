using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestPreferredSync()
    {
        const string Juno = "Juno Farrow",
            Sela = "Sela Marsh";
        var (stats, sync, config, here) = (plugin.PairStats, plugin.PreferredSync, plugin.Config, plugin.HomeWorld);
        var who = plugin.People.ReadNearby().ToDictionary(p => p.Name, p => p.Address);
        string light = "Connected",
            player = "Connected";
        var now = DateTime.UtcNow;
        config.Popouts.Clear();
        (config.TellWindow, config.PairIds) = (false, false);
        plugin.SyncPopouts();
        (stats.Read, stats.ReadModel) = (PairTestData.Files, PairTestData.Model);
        stats.Mods.ReadEffects = _ => [];
        HashSet<string> paused = [],
            offline = [],
            zone = [],
            bare = [];
        List<string> sent = [];
        var installed = true;
        plugin.People.AskSync = (p, _) => p == "LightlessSync" && !installed ? null : [who[Juno], who[Sela]];
        SyncPair Of(string plugin, string uid, string name) =>
            new(plugin, uid, zone.Contains(uid) ? PairKind.Zone : PairKind.Shell, ["Tea Party"])
            {
                ShellIds = ["SHELL"],
                Paused = paused.Contains(uid),
                Address = paused.Contains(uid) ? 0 : who[name],
                Cost = paused.Contains(uid) || bare.Contains(uid) ? null : ModCost.FromSync(90 * PairTestData.Mb, 1000, 1),
            };
        stats.ReadSyncs = remembered =>
            new[] { Of(SyncInside.Lightless, "LJ", Juno), Of(SyncInside.PlayerSync, "PJ", Juno), Of(SyncInside.PlayerSync, "PS", Sela) }
                .Where(s => (s.Plugin == SyncInside.Lightless ? light : player) == "Connected" && !offline.Contains(s.Uid))
                .Where(s => !s.Paused || remembered(s.Plugin, s.Uid))
                .ToList();
        stats.ReadState = p => p == SyncInside.Lightless ? light : player;
        var self = "ME";
        stats.ReadSelf = _ => self;
        stats.SendPause = (s, pause) =>
        {
            sent.Add($"{s.Uid} {(pause ? "off" : "on")}");
            return pause ? paused.Add(s.Uid) : paused.Remove(s.Uid);
        };
        List<string> again = [];
        stats.SendReapply = s =>
        {
            again.Add(s.Uid);
            return true;
        };
        stats.ReadBroadcasts = () => Broadcasts.None;
        // Not asked for real while both plugins are said to be on: without Dalamud around, that never comes back.
        stats.ReadShells = _ => [];
        sync.Clock = () => now;
        var usual = (stats.Between, stats.Quiet);
        stats.Between = stats.Quiet = TimeSpan.FromSeconds(0.05);
        stats.Pace.Most = 0;
        // The next look was still set by the usual time.
        Thread.Sleep(550);
        void After(double seconds)
        {
            for (var i = 0; i < 2; i++)
            {
                now = now.AddSeconds(seconds / 2);
                plugin.People.Refresh();
                Thread.Sleep(60);
                Frames(3);
            }
        }
        string Sent()
        {
            var all = string.Join(",", sent);
            sent.Clear();
            return all;
        }

        ClickOn(5, 5);
        plugin.Side.Show(SidePanel.Pairs);
        After(60);
        Ok("prefer: nobody is paused unless you pick one", Sent() == "" && !sync.Works);
        again.Clear();
        config.PreferSync = SyncInside.Lightless;
        sync.Changed();
        After(4);
        Ok("prefer: who is in both is paused in the other right away", Sent() == "PJ off");
        After(1);
        Ok("reapply: not before the other is done", again.Count == 0, string.Join(",", again));
        After(8);
        Ok("reapply: the one that stays puts their mods back", again is ["LJ"], string.Join(",", again));
        again.Clear();
        Ok("prefer: the tab says so", Paint.Letters().Contains("1pausedinPlayerSync"), Paint.Letters());
        ImGui.GetIO().AddMousePosEvent(plugin.Window.At.X + plugin.Window.Width + 80, plugin.Window.At.Y + 36);
        After(1);
        Shot("prefer");
        Ok("prefer: their card says why", Paint.Letters().Contains("YoupreferLightless"), Paint.Letters());
        var (menu, taken, screen) = (new Vector2(200, 300), plugin.Window.Taken(), (Vector2.Zero, new Vector2(W, H)));
        var at = MenuSpot.Find(menu, ImGui.GetMousePos(), taken, screen);
        var drawn = plugin.Side.Drawn;
        Ok("game menu: not under the side tabs", taken.Contains(drawn) && at.X >= drawn.At.X + drawn.Size.X, at);
        var isOpen = GameActions.GameMenuOpen;
        GameActions.GameMenuOpen = () => true;
        Frames(3);
        Ok("game menu: no card on top of it", !Paint.Letters().Contains("YoupreferLightless"), Paint.Letters());
        GameActions.GameMenuOpen = isOpen;
        ImGui.GetIO().AddMousePosEvent(5, 5);
        After(120);
        Ok("prefer: and that was all", Sent() == "");

        Ok("reapply: only once", again.Count == 0, string.Join(",", again));

        light = "Reconnecting";
        After(12);
        light = "Connected";
        After(40);
        Ok("prefer: a short reconnect changes nothing", Sent() == "");
        light = "Offline";
        After(60);
        Ok("prefer: they resume when the preferred one is down", Sent() == "PJ on" && config.PausedTwice.Count == 0);
        light = "Connected";
        After(60);
        Ok("prefer: and pause again once it is back", Sent() == "PJ off");

        plugin.Side.Show("");
        (light, player) = ("Offline", "Offline");
        After(60);
        Ok("prefer: with both down it waits", Sent() == "" && config.PausedTwice.Count == 1);
        player = "Connected";
        After(20);
        Ok("prefer: for the other to be back, also with the list closed", Sent() == "PJ on");
        light = "Connected";
        After(60);
        Sent();

        offline.Add("LJ");
        After(6);
        offline.Clear();
        After(6);
        Ok("prefer: a quick relog changes nothing", Sent() == "");
        offline.Add("LJ");
        After(14);
        After(14);
        Ok("prefer: someone offline in the preferred one resumes", Sent() == "PJ on");
        offline.Clear();
        After(20);
        Ok("prefer: and is paused again when they are back", Sent() == "PJ off");

        plugin.Side.Show(SidePanel.Pairs);
        After(1);
        var juno = stats.All.First(p => p.Name == Juno);
        stats.Pause(juno, true);
        After(60);
        Ok("prefer: pausing someone in both keeps them paused in both", Sent() == "LJ off" && paused.SetEquals(["LJ", "PJ"]));
        stats.Pause(stats.All.First(p => p.Name == Juno), false);
        After(60);
        Ok("prefer: resuming them brings back only the preferred one", Sent() == "LJ on" && config.PausedTwice.Count == 1);
        plugin.Window.OpenPlayer(Juno, here);
        After(1);
        Shot("prefer-menu");
        Ok(
            "prefer: the menu has each plugin apart",
            Paint.Letters().Contains("Lightless") && Paint.Letters().Contains("PlayerSync"),
            Paint.Letters()
        );
        ClickOn(5, 5);

        self = "ALT";
        light = "Offline";
        After(60);
        Ok("prefer: another account of yours is kept apart", Sent() == "" && config.PausedTwice.Count == 1);
        (self, light) = ("ME", "Connected");
        After(60);
        Ok("prefer: and the first still knows its own", Sent() == "" && config.PausedTwice.Count == 1);
        var state = OtherPlugins.State;
        OtherPlugins.State = _ => PluginState.On;
        SettingsPage("Side tabs", true);
        ImGui.GetIO().AddMousePosEvent(300, 350);
        Frames(2);
        for (var i = 0; i < 12; i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, -2);
            Frames(2);
        }
        Shot("prefer-settings");
        OtherPlugins.State = state;
        Ok("prefer: can be set", Paint.Letters().Contains("Preferredsync"));
        plugin.Settings.IsOpen = false;
        Frames(2);

        config.PreferSync = SyncInside.PlayerSync;
        zone.Add("PJ");
        sync.Changed();
        After(60);
        Ok("prefer: someone only there through ZoneSync isn't in both", Sent() == "PJ on");
        config.PreferZone = true;
        sync.Changed();
        After(4);
        Ok("prefer: unless you count ZoneSync", Sent() == "LJ off");
        config.PreferZone = false;
        sync.Changed();
        After(30);
        Ok("prefer: and they resume when you no longer do", Sent() == "LJ on");
        config.PreferSync = SyncInside.Lightless;
        sync.Changed();
        After(60);
        Ok("prefer: nobody is paused in ZoneSync", Sent() == "");
        zone.Clear();
        bare.Add("LJ");
        offline.Add("LJ");
        After(4);
        offline.Clear();
        After(12);
        Ok("prefer: waits for the preferred one to load them", Sent() == "");
        After(60);
        Ok("prefer: but not forever, for someone without mods", Sent() == "PJ off");
        bare.Clear();

        var (read, asked, askSync, readSyncs) = (0, 0, plugin.People.AskSync, stats.ReadSyncs);
        (plugin.People.AskSync, stats.ReadSyncs) = (
            (p, call) =>
            {
                asked++;
                return askSync(p, call);
            },
            remembered =>
            {
                read++;
                return readSyncs(remembered);
            }
        );
        config.PairTab = false;
        After(10);
        Ok("prefer: switching pairs off resumes who was paused", Sent() == "PJ on" && !sync.Works, string.Join(",", paused));
        read = 0;
        After(60);
        Ok("prefer: and then no pair is read any more", read == 0 && Sent() == "" && stats.Count == 0, read);
        // Once a second by itself, and the pause between is only for this test.
        (config.SyncIcon, config.ListSync) = (false, false);
        Thread.Sleep(1100);
        Frames(3);
        asked = 0;
        Thread.Sleep(1100);
        Frames(3);
        Ok("prefer: without the icons the sync plugins aren't asked at all", asked == 0 && !plugin.People.HasSync, asked);
        (config.SyncIcon, config.ListSync) = (true, true);
        config.PairTab = true;
        (plugin.People.AskSync, stats.ReadSyncs) = (askSync, readSyncs);
        Thread.Sleep(1100);
        Frames(3);
        After(60);
        After(60);
        Ok("prefer: back on, it starts again", Sent() == "PJ off", string.Join(",", paused));

        installed = false;
        After(60);
        Ok("prefer: turning the preferred plugin off resumes too", Sent() == "PJ on");
        installed = true;
        After(60);
        Sent();

        stats.Pause(new SyncPair(SyncInside.PlayerSync, "PJ", PairKind.Direct, []), false);
        After(120);
        Ok("prefer: who you resume yourself stays", Sent() == "PJ on");
        sync.Changed();
        paused.Add("PJ");
        After(60);
        light = "Offline";
        After(60);
        Ok("prefer: who you paused yourself is left alone", Sent() == "" && paused.Contains("PJ"));
        paused.Clear();
        light = "Connected";
        After(60);
        Sent();
        config.PreferSync = "";
        sync.Changed();
        After(2);
        Ok("prefer: everyone resumes when you no longer prefer one", Sent() == "PJ on" && !sync.Works);
        plugin.Settings.IsOpen = false;

        again.Clear();
        After(4);
        paused.Add("LJ");
        After(4);
        After(8);
        Ok("reapply: also for a pause made elsewhere", again is ["PJ"], string.Join(",", again));
        paused.Clear();

        // Another plugin that keeps the other one of the two: it pauses the preferred one as soon as both are on.
        config.PreferSync = SyncInside.Lightless;
        sync.Changed();
        After(4);
        Sent();
        var swaps = 0;
        for (var i = 0; i < 12; i++)
        {
            paused.Add("LJ");
            After(14);
            After(14);
            swaps += Sent().Length > 0 ? 1 : 0;
            paused.Remove("LJ");
            After(14);
            swaps += Sent().Length > 0 ? 1 : 0;
        }
        Ok("prefer: doesn't fight another plugin that pauses", swaps <= 4 && !paused.Contains("PJ"), $"{swaps} {string.Join(",", paused)}");
        config.PreferSync = "";
        sync.Changed();
        After(4);
        Sent();
        TestPairRequests(who[Juno]);
        (stats.Between, stats.Quiet) = usual;
        TestOwnShells();
    }

    private void TestPairRequests(nint juno)
    {
        const string Juno = "Juno Farrow";
        var (stats, here, w) = (plugin.PairStats, plugin.HomeWorld, plugin.Window);
        List<string> cycled = [],
            asked = [];
        stats.SendCycle = s =>
        {
            cycled.Add(s.Uid);
            return true;
        };
        var works = true;
        stats.SendRequest = (sync, player) =>
        {
            asked.Add(sync + (player == juno ? "" : " to someone else"));
            return works;
        };
        void Menu(string name, bool more = true)
        {
            ClickOn(5, 5);
            w.OpenPlayer(name, here);
            Frames(3);
            Thread.Sleep(550);
            Frames(4);
            if (more)
                Inside("More");
        }
        void Click(string word, int down = 0)
        {
            var at = Paint.Find(word) ?? new Vector2(5, 5);
            ClickOn(at.X + 4, at.Y + 5 + down);
            Frames(3);
        }
        w.Open(Convs.Near);
        Menu(Juno);
        Shot("sync-menu");
        Ok("pair request: for someone who is only a syncshell pair", Paint.Letters().Contains("Sendpairrequest"), Paint.Letters());
        Click("Sendpairrequest");
        Thread.Sleep(350);
        Frames(4);
        Shot("pair-request");
        var both = Paint.Find("Sendpairrequest") ?? Vector2.Zero;
        ImGui.GetIO().AddMousePosEvent(both.X + 60, both.Y + 5);
        Frames(3);
        ClickOn(both.X + 230, both.Y + 5);
        Frames(3);
        Ok("pair request: sent once, to them", asked is [SyncInside.Lightless or SyncInside.PlayerSync], string.Join(",", asked));
        Ok("pair request: and says so", plugin.Store.Get(Convs.Near)[^1].Text.EndsWith("pair request sent to Juno Farrow."));
        works = false;
        Menu("Sela Marsh", false);
        Inside("PlayerSync");
        Shot("sync-menu-one");
        Ok("cycle pause: for someone in one", Paint.Letters().Contains("Cyclepause"), Paint.Letters());
        Click("Cyclepause");
        Ok("cycle pause: asked once", cycled is ["PS"], string.Join(",", cycled));
        ClickOn(5, 5);
        var read = stats.ReadSyncs!;
        stats.ReadSyncs = r => read(r).ConvertAll(s => s with { Kind = PairKind.Direct });
        Menu(Juno);
        Ok("pair request: not for a direct pair", !Paint.Letters().Contains("Sendpairrequest"), Paint.Letters());
        stats.ReadSyncs = read;
        Menu("Hale Winter");
        Ok("pair request: for someone nearby who is no pair", Paint.Letters().Contains("Sendpairrequest"), Paint.Letters());
        Menu("Nell Ashby");
        Ok(
            "pair request: not for someone who isn't here",
            Paint.Letters().Contains("Deathroll") && !Paint.Letters().Contains("Sendpairrequest"),
            Paint.Letters()
        );
        ClickOn(5, 5);
        plugin.Side.Show(SidePanel.Pairs);
    }

    private void TestPausedBefore(List<string> asked, Action wait, Action<string, float> at, float end)
    {
        var (stats, names) = (plugin.PairStats, plugin.Config.PausedNames);
        SyncPair Gone(string uid, PairKind kind, string note = "", params string[] shells) =>
            new(SyncInside.Lightless, uid, kind, [])
            {
                ShellIds = shells,
                Note = note,
                Paused = true,
            };
        List<SyncPair> away =
        [
            Gone("AWAY1", PairKind.Direct),
            Gone("AWAY2", PairKind.Shell, "from the tavern", "SHELL", "OTHER"),
            Gone("AWAY3", PairKind.Direct),
            Gone("AWAY4", PairKind.Shell, "", "BEFORE"),
            Gone("AWAY5", PairKind.Direct, "", "BEFORE"),
        ];
        names.Clear();
        names["Lightless:AWAY3"] = "Wren Halloway@Omega";
        // Put on hold earlier in these tests, which is another way for one to stay in the list.
        var read = stats.ReadShells!;
        stats.ReadShells = which =>
            which.Select(w => new SyncShell(w.Plugin, w.Id, w.Id == "BEFORE" ? "Night Garden" : "Tea Party", w.Id == "BEFORE")).ToList();
        stats.ReadAllShells = who => who == SyncInside.Lightless ? [new SyncShell(who, "BEFORE", "Night Garden", true)] : [];
        stats.ReadPaused = who => who == SyncInside.Lightless ? away : [];
        stats.SendPause = (s, pause) =>
        {
            asked.Add($"{s.Uid} {(pause ? "off" : "on")}");
            away.RemoveAll(p => p.Uid == s.Uid);
            return true;
        };
        asked.Clear();
        stats.Clear();
        plugin.Side.Show("");
        Frames(3);
        plugin.Side.Show(SidePanel.Pairs);
        wait();
        wait();
        Shot("paused-before");
        Ok(
            "paused before: a syncshell paused before connecting is listed",
            Paint.Letters().Contains("NightGarden") && Paint.Letters().Contains("paused"),
            Paint.Letters()
        );
        Ok(
            "paused before: people by name, note or ID, names first",
            Paint.Letters().Contains("Paused(4)") && stats.Paused.Select(p => p.Sync.Uid).ToList() is ["AWAY3", "AWAY1", "AWAY5", "AWAY2"],
            string.Join(",", stats.Paused.Select(p => p.Sync.Uid))
        );
        Ok("paused before: not who is only paused with their syncshell", !Paint.Letters().Contains("AWAY4"), Paint.Letters());
        at("WrenHalloway", 0);
        Shot("paused-before-who");
        Ok("paused before: pointing at one says who", Paint.Letters().Contains("Lightless:AWAY3"), Paint.Letters());
        plugin.HideNames(true);
        Frames(3);
        Ok("paused before: not while names are hidden", !Paint.Letters().Contains("Paused("), Paint.Letters());
        plugin.HideNames(false);
        Frames(3);
        var spot = Paint.Find("fromthetavern") ?? new Vector2(-1);
        ClickOn(end, spot.Y + 5);
        wait();
        Ok(
            "paused before: can be resumed, and is gone from the list",
            asked is ["AWAY2 on"] && stats.Paused.Count == 3,
            string.Join(",", asked)
        );
        for (var i = 0; i < 9; i++)
            away.Add(Gone("MANY" + i, PairKind.Direct));
        var (shellsFor, pausedIn, reads) = (stats.ReadAllShells, stats.ReadPaused, new List<int>());
        stats.ReadAllShells = who => Counted(shellsFor(who));
        stats.ReadPaused = who => Counted(pausedIn(who));
        T Counted<T>(T read)
        {
            reads.Add(ImGui.GetFrameCount());
            return read;
        }

        stats.Clear();
        wait();
        Frames(4);
        Ok(
            "paused before: one thing is read in a frame",
            reads.Count >= 4 && reads.Distinct().Count() == reads.Count,
            string.Join(",", reads)
        );
        (stats.ReadAllShells, stats.ReadPaused) = (shellsFor, pausedIn);
        Shot("paused-before-many");
        Ok(
            "paused before: only a few of many",
            Paint.Letters().Contains("Paused(12)") && Paint.Letters().Contains("Show7more") && !Paint.Letters().Contains("MANY8"),
            Paint.Letters()
        );
        spot = Paint.Find("Show7more") ?? new Vector2(-1);
        ClickOn(spot.X + 5, spot.Y + 5);
        Frames(4);
        Shot("paused-before-all");
        Ok("paused before: and all of them when asked", !Paint.Letters().Contains("more") && stats.Paused.Count == 12, Paint.Letters());
        away.Clear();
        names.Clear();
        ImGui.GetIO().AddMousePosEvent(5, 5);
        stats.Clear();
        wait();
        Ok("paused before: no title without anyone", !Paint.Letters().Contains("Paused("), Paint.Letters());
        stats.ReadShells = read;
    }

    private void TestOwnShells()
    {
        var (stats, asked, off) = (plugin.PairStats, new List<string>(), false);
        stats.ReadShells = which =>
            which
                .Select(w => new SyncShell(
                    w.Plugin,
                    w.Id,
                    w.Plugin == SyncInside.PlayerSync ? "Tea Party" : "Lantern Night",
                    off && w.Plugin == SyncInside.PlayerSync
                ))
                .ToList();
        stats.SendPauseShell = (s, pause) =>
        {
            asked.Add($"{s.Plugin} {s.Id} {(pause ? "off" : "on")}");
            return true;
        };
        void Wait()
        {
            Thread.Sleep(550);
            Frames(4);
        }
        void At(string word, float right)
        {
            var at = Paint.Find(word) ?? new Vector2(-1);
            ImGui.GetIO().AddMousePosEvent(right > 0 ? right : at.X + 5, at.Y + 5);
            Frames(4);
        }
        var end = plugin.Window.At.X + plugin.Window.Width + 27 + plugin.Config.SideWidth - 16;
        plugin.Side.Show(SidePanel.Pairs);
        Wait();
        Ok(
            "shells: listed with how many are here",
            Paint.Letters().Contains("Yoursyncshells") && Paint.Letters().Contains("2here"),
            Paint.Letters()
        );
        At("TeaParty", 0);
        Shot("shells");
        Ok(
            "shells: pointing at one says who",
            Paint.Letters().EndsWith("SelaMarsh") || Paint.Letters().Contains("PlayerSyncJunoFarrow"),
            Paint.Letters()
        );
        At("TeaParty", end);
        Shot("shells-button");
        Ok("shells: can be paused", Paint.Letters().Contains("Pausethissyncshell"), Paint.Letters());
        var spot = Paint.Find("TeaParty") ?? new Vector2(-1);
        ClickOn(end, spot.Y + 5);
        Frames(3);
        Ok("shells: once per click", asked is ["PlayerSync SHELL off"], string.Join(",", asked));
        off = true;
        var read = stats.ReadSyncs!;
        stats.ReadSyncs = r => read(r).Where(s => s.Plugin != SyncInside.PlayerSync).ToList();
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Wait();
        Shot("shells-paused");
        Ok(
            "shells: a paused one stays, also with nobody of it here",
            Paint.Letters().Contains("TeaParty") && Paint.Letters().Contains("paused"),
            Paint.Letters()
        );
        plugin.HideNames(true);
        Frames(3);
        Ok("shells: not while names are hidden", !Paint.Letters().Contains("TeaParty"), Paint.Letters());
        plugin.HideNames(false);
        Frames(3);
        spot = Paint.Find("TeaParty") ?? new Vector2(-1);
        ClickOn(end, spot.Y + 5);
        Frames(3);
        Ok("shells: and can be resumed", asked is [_, "PlayerSync SHELL on"], string.Join(",", asked));

        var (states, reading) = (new Dictionary<string, string>(), stats.ReadState);
        stats.ReadState = who => states.GetValueOrDefault(who, "Connected");
        stats.SendConnect = (who, on) =>
        {
            asked.Add($"{who} {(on ? "connect" : "disconnect")}");
            return true;
        };
        stats.ReadAllShells = who => [new SyncShell(who, "FAR2", "Quiet Lanterns", true), new SyncShell(who, "FAR1", "Garden Club", false)];
        var line = ImGui.GetTextLineHeight() + 4;
        var sync = plugin.Window.At + new Vector2(plugin.Window.Width + 27 + 12 + ImGui.CalcTextSize("Pairs").X + 5 + 10, 28 - line + 8);
        void Pick(string word)
        {
            var at = Paint.Find(word) ?? new Vector2(-1);
            ClickOn(at.X + 5, at.Y + 5);
            Frames(3);
        }
        asked.Clear();
        Wait();
        ClickOn(sync.X, sync.Y, 1);
        Shot("sync-menu");
        Ok("sync menu: both can be disconnected at once", Paint.Letters().Contains("Disconnectboth"), Paint.Letters());
        At("Pausesyncshells", 0);
        Frames(20);
        Shot("sync-menu-shells");
        Ok(
            "sync menu: every syncshell, also with nobody here, by name",
            Paint.Letters().Contains("GardenClubQuietLanterns"),
            Paint.Letters()
        );
        Pick("GardenClub");
        Ok("sync menu: one is paused", asked is ["Lightless FAR1 off"], string.Join(",", asked));
        ClickOn(sync.X, sync.Y, 1);
        At("Pausesyncshells", 0);
        Frames(20);
        Pick("QuietLanterns");
        Ok("sync menu: a paused one is resumed", asked is [_, "Lightless FAR2 on"], string.Join(",", asked));
        asked.Clear();
        ClickOn(sync.X, sync.Y, 1);
        Pick("Disconnect");
        Ok("sync menu: disconnects one", asked is ["Lightless disconnect"], string.Join(",", asked));
        states[SyncInside.Lightless] = "Disconnecting";
        Wait();
        ClickOn(sync.X, sync.Y, 1);
        Pick("Connect");
        Ok("sync menu: not again while it is still busy", asked.Count == 1, string.Join(",", asked));
        ClickOn(5, 5);
        states[SyncInside.Lightless] = "Disconnected";
        Wait();
        ClickOn(sync.X, sync.Y, 1);
        Shot("sync-menu-off");
        Ok(
            "sync menu: not both while only one is off, and no syncshells",
            !Paint.Letters().Contains("both") && !Paint.Letters().Contains("Pausesyncshells"),
            Paint.Letters()
        );
        Pick("Connect");
        Ok("sync menu: connects it again", asked is [_, "Lightless connect"], string.Join(",", asked));
        states[SyncInside.PlayerSync] = "Disconnected";
        asked.Clear();
        Wait();
        ClickOn(sync.X, sync.Y, 1);
        Pick("Connectboth");
        Ok("sync menu: connects both", asked is ["Lightless connect", "PlayerSync connect"], string.Join(",", asked));
        ClickOn(5, 5);
        states.Clear();
        TestPausedBefore(asked, Wait, At, end);
        (stats.ReadState, stats.ReadPaused, stats.ReadAllShells) = (reading, _ => [], _ => []);
        ImGui.GetIO().AddMousePosEvent(5, 5);
        plugin.Side.Show("");
        plugin.People.AskSync = (_, _) => null;
        plugin.People.Refresh();
        Frames(4);
    }
}
