using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestPairs()
    {
        const string Juno = "Juno Farrow";
        var (stats, config) = (plugin.PairStats, plugin.Config);
        config.Popouts.Clear();
        config.TellWindow = false;
        config.PairIds = false;
        plugin.SyncPopouts();
        Frames(3);
        (stats.Read, stats.ReadModel) = (PairTestData.Files, PairTestData.Model);
        stats.ReadSyncs = _ => [];
        stats.ReadBroadcasts = () => Broadcasts.None;
        stats.Mods.ReadEffects = _ => [];
        stats.ReadState = _ => "Connected";
        Ok("pairs: nothing is measured while the list is closed", stats.All.Count == 0, stats.All.Count);
        plugin.Side.Show(SidePanel.Pairs);
        for (var i = 0; i < 40 && !(stats.All.Count > 0 && stats.All.All(p => p.Cost is not null)); i++)
        {
            Thread.Sleep(50);
            Frames(2);
        }
        Frames(3);
        Shot("pairs");
        var page = Paint.Letters();
        var juno = stats.All.FirstOrDefault(p => p.Name == Juno)?.Cost;
        Ok("pairs: a pair's mods are added up", juno is { Memory: 216 * PairTestData.Mb, Triangles: 240_000, Files: 3 }, juno);
        Ok(
            "pairs: only pairs are listed",
            stats.All.All(p => plugin.People.SyncedBy(p.Name, p.World).Length > 0) && stats.All.Count == 2,
            stats.All.Count
        );
        Ok("pairs: a shared file counts once in the total", stats.Total.Memory == 220 * PairTestData.Mb, stats.Total);
        Ok("pairs: the heaviest comes first", page.Contains("216MBJunoFarrow34MBSelaMarsh"), page);
        ImGui.GetIO().AddMousePosEvent(plugin.Window.At.X + plugin.Window.Width + 60, plugin.Window.At.Y + 36);
        Frames(6);
        Shot("pairs-hover");
        Ok("pairs: pointing at one shows the details", Paint.Letters().Contains("216MBGPUmemory240ktriangles3files"), Paint.Letters());
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(4);
        config.PairSort = PairSort.Triangles;
        Frames(3);
        Ok("pairs: can go by triangles", Paint.Letters().Contains("900kSelaMarsh240kJunoFarrow"), Paint.Letters());
        config.PairSort = PairSort.Name;
        Frames(3);
        Ok("pairs: can go by name", Paint.Letters().Contains("216MBJunoFarrow34MBSelaMarsh"), Paint.Letters());
        var read = plugin.Neighbours.Read;
        plugin.Neighbours.Read = () => stats.All.Select(p => new Neighbours.Person(p.Name, p.World, p.Name == Juno ? 12 : 3)).ToList();
        Thread.Sleep(1100);
        ClickOn(plugin.Side.Drawn.At.X + plugin.Side.Drawn.Size.X - 37, plugin.Window.At.Y + 14);
        Frames(4);
        Shot("pairs-sort");
        var nearest = Paint.FindLowest("Nearest") ?? new Vector2(5, 5);
        ClickOn(nearest.X + 6, nearest.Y + 6);
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(4);
        Ok(
            "pairs: can go by distance, from the menu",
            config.PairSort == PairSort.Distance && Paint.Letters().Contains("3ySelaMarsh12yJunoFarrow"),
            Paint.Letters()
        );
        plugin.Neighbours.Read = read;
        config.PairSort = PairSort.Memory;
        var search = plugin.Side.Drawn.At.X + plugin.Side.Drawn.Size.X - 17;
        ClickOn(search, plugin.Window.At.Y + 14);
        Frames(4);
        Type("mars");
        Frames(4);
        Shot("pairs-find");
        Ok(
            "pairs: finding someone",
            Paint.Letters().Contains("34MBSelaMarsh") && !Paint.Letters().Contains("216MBJunoFarrow"),
            Paint.Letters()
        );
        Type("zzz");
        Frames(4);
        Ok("pairs: or nobody", Paint.Letters().Contains("Nobodybythatname"), Paint.Letters());
        ClickOn(search, plugin.Window.At.Y + 14);
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(4);
        Ok("pairs: closing it brings everyone back", Paint.Letters().Contains("216MBJunoFarrow34MBSelaMarsh"), Paint.Letters());
        plugin.HideNames(true);
        Frames(3);
        Ok("pairs: names can be hidden", !Paint.Letters().Contains("34MBSelaMarsh"), Paint.Letters());
        plugin.HideNames(false);
        stats.Read = _ => throw new InvalidOperationException("the game changed");
        Thread.Sleep(3100);
        Frames(4);
        Ok("pairs: a failure leaves an empty list", stats.All.Count == 0 || stats.All.All(p => p.Cost is null), stats.All.Count);
        stats.Read = PairTestData.Files;
        plugin.Side.Show("");
        Frames(4);
        Ok("pairs: closing it lets go of everything", stats.All.Count == 0 && stats.Total == default, stats.All.Count);
        TestSyncDetails();
    }

    private void TestSyncDetails()
    {
        var (stats, config, now) = (plugin.PairStats, plugin.Config, DateTime.UtcNow);
        plugin.People.AskSync = (p, _) => p == "LightlessSync" ? [200, 300, 500] : [300, 400];
        plugin.People.Refresh();
        var paused = new HashSet<string>();
        SyncPair Of(string plugin, nint address, PairKind kind, string shell, long mb, Heard? sound = null) =>
            new(plugin, "U" + address, kind, shell.Length > 0 ? [shell] : [])
            {
                Address = paused.Contains("U" + address) ? 0 : address,
                Paused = paused.Contains("U" + address),
                HasProfile = kind != PairKind.Zone,
                Cost = paused.Contains("U" + address) ? null : ModCost.FromSync(mb * PairTestData.Mb, mb * 1500, mb * PairTestData.Mb),
                Sound = sound,
            };
        stats.ReadSyncs = remembered =>
            new[]
            {
                Of(SyncInside.Lightless, 200, PairKind.Direct, "Tea Party", 393, new Heard(now, true)),
                Of(SyncInside.Lightless, 300, PairKind.Shell, "Tea Party", 263),
                Of(SyncInside.PlayerSync, 300, PairKind.Direct, "", 250),
                Of(SyncInside.PlayerSync, 400, PairKind.Zone, "", 120, new Heard(now.AddMinutes(-2), false)),
                Of(SyncInside.Lightless, 500, PairKind.Shell, "", 90),
            }
                .Where(s => !s.Paused || remembered(s.Plugin, s.Uid))
                .ToList();
        List<(string, bool)> sent = [];
        var opened = "";
        stats.SendPause = (who, pause) =>
        {
            sent.Add((who.Uid, pause));
            return pause ? paused.Add(who.Uid) : paused.Remove(who.Uid);
        };
        stats.SendProfile = who => (opened = who.Uid).Length > 0;
        void Later()
        {
            Thread.Sleep(550);
            Frames(4);
        }
        void Point(float x, int row, bool click = false)
        {
            var line = ImGui.GetTextLineHeight() + 4;
            var io = ImGui.GetIO();
            io.AddMousePosEvent(plugin.Window.At.X + plugin.Window.Width + x, plugin.Window.At.Y + 28 + (row * line) + 8);
            Frames(4);
            if (!click)
                return;
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            io.AddMouseButtonEvent(0, false);
            Frames(2);
        }

        Action<nint, string, string>? loaded = null;
        var listening = false;
        stats.Mods.Update(false);
        stats.Mods.Listen = (heard, on) => (loaded, listening) = (heard, on);
        stats.Mods.ReadMoves = who => who == 300 ? [7] : [];
        stats.Mods.NameOf = _ => "emote/dance01";
        HashSet<nint> glowing = [];
        stats.Mods.ReadEffects = _ => glowing;
        var off = new Dictionary<string, PairParts> { ["U500"] = PairParts.Vfx };
        var inner = stats.ReadSyncs;
        stats.ReadSyncs = r => inner(r).ConvertAll(s => s with { Off = off.GetValueOrDefault(s.Uid) });
        plugin.Side.Show(SidePanel.Pairs);
        glowing = [400];
        Later();
        Ok("parts: VFX that were already there show", stats.All.Single(p => p.Vfx is not null).Vfx is { Playing: true });
        plugin.Config.PairEffects = false;
        Later();
        Ok(
            "performance: animations and VFX can be off",
            !listening && stats.All.Count > 0 && stats.All.All(p => p.Vfx is null),
            $"{listening} {stats.All.Count} {stats.All.Count(p => p.Vfx is not null)}"
        );
        plugin.Config.PairEffects = true;
        glowing = [];
        plugin.Side.Show("");
        Frames(4);
        var (reads, read) = (0, stats.ReadSyncs);
        stats.ReadSyncs = r =>
        {
            reads++;
            return read(r);
        };
        plugin.Window.GetType().GetMethod("Tuck", Any)!.Invoke(plugin.Window, null);
        stats.GetType().GetField("next", Any)!.SetValue(stats, default(DateTime));
        Frames(4);
        Ok("performance: pairs aren't read while the chat is hidden", reads == 0, reads);
        plugin.Window.Untuck();
        Frames(4);
        Ok("performance: and are once it's back", reads == 1, reads);
        stats.ReadSyncs = read;
        stats.Mods.Update(false);
        List<string> switched = [];
        stats.SendSwitch = (who, part, turnOff) =>
        {
            switched.Add($"{who.Plugin} {who.Uid} {part} {turnOff}");
            off[who.Uid] = turnOff ? off.GetValueOrDefault(who.Uid) | part : off.GetValueOrDefault(who.Uid) & ~part;
            return true;
        };
        plugin.Side.Show(SidePanel.Pairs);
        Later();
        Ok("parts: Penumbra is listened to", listening);
        List<string> windows = [];
        stats.SendOpenWindow = who =>
        {
            windows.Add(who);
            return true;
        };
        var buttonsAt = 27 + 12 + ImGui.CalcTextSize("Pairs").X + 5 + 10;
        Point(buttonsAt, -1, true);
        Shot("syncs-open");
        Point(buttonsAt + 20 + 12, -1, true);
        Ok("syncs: each has its own count", stats.CountIn(SyncInside.Lightless) == 3 && stats.CountIn(SyncInside.PlayerSync) == 2);
        ImGui.GetIO().AddMousePosEvent(5, 5);
        plugin.Listener.Put(
            new ChatMessage
            {
                Time = DateTime.Now,
                Type = XivChatType.SystemMessage,
                Conv = Convs.Log,
                Body = [],
                Text = "[PlayerSync] Info: Your PlayerSync token will refresh in about 5 minutes.",
            }
        );
        Frames(3);
        Shot("syncs-refresh");
        Ok("syncs: a coming refresh is told", Paint.Letters().Contains("PlayerSyncrefreshesin5min"), Paint.Letters());
        stats.ReadState = who => who == SyncInside.PlayerSync ? "Reconnecting" : "Connected";
        Later();
        Shot("syncs-reconnect");
        Ok("syncs: and the reconnect", Paint.Letters().Contains("PlayerSyncisreconnecting"), Paint.Letters());
        stats.ReadState = _ => "Connected";
        Later();
        Ok("syncs: and it goes away", stats.Notes.Count == 0, string.Join(";", stats.Notes));
        Ok("syncs: each plugin can be opened", windows is [SyncInside.Lightless, SyncInside.PlayerSync], string.Join(",", windows));
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(3);
        loaded!(300, "chara/human/c0801/animation/a0001/bt_common/emote/dance01.pap", @"C:\mods\dance.pap");
        loaded(200, "vfx/common/eff/glow.avfx", @"|x|C:\mods\glow.avfx");
        loaded(400, "vfx/common/eff/plain.avfx", "vfx/common/eff/plain.avfx");
        Later();
        Shot("syncs");
        Ok("parts: a modded dance shows while it plays", stats.All.Single(p => p.Animation is not null).Animation is { Playing: true });
        Ok("parts: modded VFX show, plain ones don't", stats.All.Count(p => p.Vfx is not null) == 1);
        Ok(
            "syncs: the plugins' own sizes are used",
            Paint.Letters().Contains("393MB") && Paint.Letters().Contains("263MB"),
            Paint.Letters()
        );
        Ok(
            "syncs: someone in both plugins is listed once",
            stats.All.Count(p => p.Syncs.Count == 2) == 1 && stats.All.Count == 4,
            stats.All.Count
        );
        Ok("syncs: a direct pair wins over a shell", stats.All.First(p => p.Syncs.Count == 2).Kind == PairKind.Direct);
        Ok(
            "syncs: the total adds up",
            stats.Total.Memory == (393 + 263 + 120 + 90) * PairTestData.Mb,
            stats.Total.Memory / PairTestData.Mb
        );

        Point(80, 0);
        Shot("syncs-hover");
        var tip = Paint.Letters();
        Ok("syncs: the tooltip names the shell", tip.Contains("LightlessDirectpair") && tip.Contains("AlsoinTeaParty"), tip);
        Ok("syncs: and the sound", tip.Contains("Moddedsoundplaying"), tip);
        var end = config.SideWidth + 27 - 6;
        Point(end - 40 - 17, 0, true);
        Ok("parts: VFX can be turned off", switched is ["Lightless U200 Vfx True"], string.Join("; ", switched));
        Later();
        Shot("syncs-off");
        Ok("parts: only one tooltip at a time", !Paint.Letters().Contains("GPUmemory"), Paint.Letters());
        Point(40, 0);
        Ok("parts: the tooltip says so", Paint.Letters().Contains("VFXoff"), Paint.Letters());
        Point(end - 40 - 17, 0, true);
        Ok("parts: and on again", switched is [_, "Lightless U200 Vfx False"], string.Join("; ", switched));
        switched.Clear();
        Shot("syncs-buttons");
        Point(end - 5 - (17 * 4), 1, true);
        Ok(
            "parts: both plugins are switched together",
            switched.Count == 2 && switched.TrueForAll(s => s.EndsWith("Animations True")),
            string.Join("; ", switched)
        );
        Later();
        Shot("syncs-both");
        off.Clear();
        Later();
        Point(end - 25, 0, true);
        Ok("syncs: the card opens their profile", opened == "U200" && sent.Count == 0, opened);
        Point(end - 10, 0, true);
        Ok("syncs: pause is sent once", sent is [("U200", true)], string.Join(",", sent));
        Point(5, 0);
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Later();
        Shot("syncs-paused");
        Ok(
            "syncs: a paused person stays in the list",
            stats.All.Count(p => p.Paused) == 1 && Paint.Letters().Contains("paused"),
            Paint.Letters()
        );
        Point(end - 10, 3, true);
        Ok("syncs: and can be resumed", sent is [_, ("U200", false)], string.Join(",", sent));
        ImGui.GetIO().AddMousePosEvent(5, 5);
        config.PairSort = PairSort.Sound;
        Later();
        Shot("syncs-sound");
        Ok("syncs: can go by sound", Paint.Letters().Contains("now") && Paint.Letters().Contains("2min"), Paint.Letters());
        config.PairSort = PairSort.Memory;

        string found = "",
            asked = "";
        stats.ReadBroadcasts = () =>
            new(
                [new Finder("Hale Winter", plugin.HomeWorld), new Finder("Juno Farrow", plugin.HomeWorld)],
                [
                    new OpenShell(SyncInside.Lightless, "Lantern Night", "Hale Winter", 0, false),
                    new OpenShell(SyncInside.PlayerSync, "Tea Party", "", 48, true),
                ]
            );
        stats.SendFinderProfile = who => (found = who.Name).Length > 0;
        stats.SendOpenShells = who => (asked = who).Length > 0;
        Later();
        Shot("syncs-finder");
        var open = Paint.Letters();
        Ok(
            "finder: people and shells are listed",
            open.Contains("Lightfinder") && open.Contains("LanternNight") && open.Contains("joined"),
            open
        );
        Point(80, 7, true);
        Frames(3);
        Shot("syncs-shell");
        Ok("finder: a shell opens its plugin", asked == SyncInside.Lightless, asked);
        Point(end - 10, 5, true);
        Ok("finder: the card opens their profile", found == "Hale Winter", found);
        plugin.Side.Show(SidePanel.Zone);
        Later();
        Shot("syncs-zone");
        ImGui.GetIO().AddMousePosEvent(5, 5);
        config.Broadcasts = false;
        plugin.Side.Show(SidePanel.Pairs);
        Later();
        Ok("finder: can be turned off", !Paint.Letters().Contains("LanternNight"), Paint.Letters());
        config.Broadcasts = true;

        // Many syncshells, one of them without a name: they wrap, and the card stays as wide as it is.
        var (few, friends) = (stats.ReadSyncs, plugin.People.ReadFriends);
        IReadOnlyList<string> many = ["Lantern Night", "Moonlit Garden", "MSS-0A1B2C3D4E5F", "Tea Party After Dark"];
        stats.ReadSyncs = r => few(r).ConvertAll(s => s with { Kind = PairKind.Shell, Shells = many });
        plugin.People.ReadFriends = () => stats.All.Select(p => (p.Name, p.World)).ToList();
        plugin.People.Refresh();
        Later();
        Point(80, 1);
        Shot("card");
        var card = Paint.Letters();
        Ok(
            "card: says how you know someone",
            card.Contains("Friend") && card.Contains("4syncshells") && card.Contains("1withoutaname"),
            card
        );
        Ok("card: without the code", !card.Contains("MSS-"), card);

        // Low on the screen, right after the card of someone with much less to say.
        var place = plugin.Window.At;
        ImGui.GetIO().AddMousePosEvent(5, 5);
        ImGui.SetWindowPos("Murmur###MurmurMain", new Vector2(place.X, H - 150));
        Frames(6);
        typeof(PersonTip).GetField("tall", Any)!.SetValue(plugin.PersonTip, 20f);
        var line = ImGui.GetTextLineHeight() + 4;
        ImGui.GetIO().AddMousePosEvent(plugin.Window.At.X + plugin.Window.Width + 80, plugin.Window.At.Y + 36 + line);
        var (shown, outside, tallest) = (0, 0, 0f);
        for (var i = 0; i < 8; i++)
        {
            Frames(1);
            var low = ImGuiP.FindWindowByName("##Tooltip_00");
            if (low.IsNull || !low.Active || low.Hidden)
                continue;
            shown++;
            tallest = Math.Max(tallest, low.Size.Y);
            if (low.Pos.Y + low.Size.Y > H || low.ViewportId != ImGui.GetMainViewport().ID)
                outside++;
        }

        Ok("card: never sticks out of the game", shown > 3 && outside == 0 && tallest > 100, $"{shown} {outside} {tallest}");
        ImGui.GetIO().AddMousePosEvent(5, 5);
        ImGui.SetWindowPos("Murmur###MurmurMain", place);
        Frames(6);
        plugin.Window.OpenPlayer("Juno Farrow", plugin.HomeWorld);
        Frames(4);
        Later();
        var row = Paint.Find("4syncshells") ?? new Vector2(-1);
        Ok("card: the menu only says how many", row.X > 0 && !Paint.Letters().Contains("MoonlitGarden"), Paint.Letters());
        ImGui.GetIO().AddMousePosEvent(row.X + 4, row.Y + 4);
        Frames(4);
        Shot("card-menu");
        Ok("card: and which ones when you point at it", Paint.Letters().Contains("MoonlitGarden"), Paint.Letters());
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(4);

        config.PairIds = true;
        stats.ReadSyncs = r =>
            few(r)
                .ConvertAll(s =>
                    s with
                    {
                        Alias = s.Plugin == SyncInside.Lightless ? "MOON" + s.Uid[1..] : "",
                        Note = s.Address == 500 ? "tank from raids" : "Juno Farrow",
                    }
                );
        Later();
        ClickOn(5, 5);
        Later();
        Shot("ids");
        var ids = Paint.Letters();
        Ok("ids: under the names, with your note", ids.Contains("MOON500tankfromraids") && ids.Contains("U400"), ids);
        Ok("ids: both plugins' for someone in both", ids.Contains("MOON300U300"), ids);
        Ok("ids: a note that is only their name is left out", !ids.Contains("MOON200JunoFarrow"), ids);
        plugin.HideNames(true);
        Frames(3);
        Ok("ids: not while names are hidden", !Paint.Letters().Contains("MOON"), Paint.Letters());
        plugin.HideNames(false);
        Point(80, 1);
        Shot("ids-card");
        plugin.Window.OpenPlayer("Juno Farrow", plugin.HomeWorld);
        Frames(4);
        Shot("syncs-player");
        Inside("Lightless");
        Ok("ids: can be copied from the menu", Paint.Letters().Contains("CopyID"), Paint.Letters());
        config.PairIds = false;
        (stats.ReadSyncs, plugin.People.ReadFriends) = (few, friends);
        plugin.People.Refresh();
        Later();
        Shot("syncs-menu");
        Ok("syncs: the player menu can pause", Paint.Letters().Contains("Pause"), Paint.Letters());
        plugin.Side.Show("");
        Frames(4);
        Shot("syncs-closed");
        Ok("syncs: the number stays while closed", stats.Count == 4 && plugin.Side.HasPairs, stats.Count);
        plugin.Side.Show(SidePanel.Pairs);
        plugin.People.AskSync = (_, _) => null;
        plugin.People.Refresh();
        Frames(4);
        Ok(
            "syncs: the tab is gone without a sync plugin",
            !plugin.Side.HasPairs && plugin.Side.Tab == "" && stats.Count == 0,
            (plugin.Side.Tab, stats.Count)
        );
        plugin.Side.Show("");
        Frames(4);
    }
}
