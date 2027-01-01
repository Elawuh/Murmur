using System.Reflection;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestSaving()
    {
        Frames(90);
        // What the messages had to do in the frames after something was clicked.
        string After(Action click, int frames = 8)
        {
            click();
            var all = "";
            for (var i = 0; i < frames; i++)
            {
                Frames(1);
                all += plugin.Cost.LastNotes;
            }

            return all;
        }

        var tab = plugin.Config.SideTab;
        var notes = After(() => plugin.Side.Show(tab == SidePanel.Zone ? "" : SidePanel.Zone));
        Ok("saving: a side tab leaves the messages alone", !notes.Contains("read again"), notes);
        plugin.Side.Show(tab);
        notes = After(() => plugin.Window.TogglePop(Convs.Party));
        Ok("saving: the main window's messages stay when something pops out", Count(notes, "read again") <= 1, notes);
        notes = After(() => plugin.Window.TogglePop(Convs.Party));
        Ok("saving: and when it goes back, only what it then shows is read", Count(notes, "read again") <= 1, notes);
        notes = After(plugin.Save);
        Ok("saving: a setting still changes the messages", notes.Contains("read again"), notes);

        // Nothing is waiting any more after this.
        var until = DateTime.Now.AddSeconds(1.3);
        while (DateTime.Now < until)
            Frames(1);
        // Not the save of once a minute, which a slow run can end up at.
        var quiet = plugin.GetType().GetField("nextQuiet", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var usual = quiet.GetValue(plugin);
        quiet.SetValue(plugin, DateTime.UtcNow.AddMinutes(1));
        written = 0;
        for (var i = 0; i < 5; i++)
            plugin.SavePlaces();
        Ok("saving: not in the middle of a click", written == 0, written);
        until = DateTime.Now.AddSeconds(1.3);
        while (DateTime.Now < until)
            Frames(1);
        Ok("saving: five changes are written once", written == 1, written);
        quiet.SetValue(plugin, usual);

        // New people get their colours one after another.
        written = 0;
        for (var i = 0; i < 4; i++)
        {
            typeof(NameColours).GetProperty("Changes")!.SetValue(Theme.Assigned, Theme.Assigned.Changes + 1);
            until = DateTime.Now.AddSeconds(1.1);
            while (DateTime.Now < until)
                Frames(1);
        }

        Ok("saving: new colours are written once a minute at most", written <= 1, written);

        var (slowly, saved) = (new List<int>(), new Murmur.Configuration());
        var file = new Murmur.SettingsFile(
            () => null,
            c =>
            {
                Thread.Sleep(150);
                slowly.Add(c.HistoryDays);
            },
            () => null,
            _ => { }
        );
        file.Load();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 1; i <= 3; i++)
        {
            saved.HistoryDays = i;
            file.SaveLater(saved, null);
        }

        var held = watch.ElapsedMilliseconds;
        Ok("saving: a slow disk does not hold up the game", held < 150, held);
        Ok(
            "saving: all of it still arrives, in order",
            file.Finish(TimeSpan.FromSeconds(10)) && slowly is [1, 2, 3],
            string.Join(" ", slowly)
        );
        TestPairsComing(After);
    }

    // In a busy place pairs come and go all the time, and most of them never say anything.
    private void TestPairsComing(Func<Action, int, string> after)
    {
        var (people, said) = (plugin.People, "Odile Pemberton");
        var (near, ask) = (people.ReadNearby, people.AskSync);
        List<(nint, string, string)> here = [];
        people.ReadNearby = () => here;
        people.AskSync = (_, _) => [901, 902];
        Say(Dalamud.Game.Text.XivChatType.Say, said, "good evening");
        // They can get a colour of their own first.
        for (var until = DateTime.Now.AddSeconds(1.3); DateTime.Now < until; )
            Frames(1);
        string Comes(nint address, string name) =>
            after(
                () =>
                {
                    here = [(address, name, plugin.HomeWorld)];
                    var until = DateTime.Now.AddSeconds(1.2);
                    while (DateTime.Now < until && people.SyncedBy(name, plugin.HomeWorld).Length == 0)
                        Frames(1);
                },
                4
            );
        var before = plugin.StyleStamp;
        Comes(901, "Rook Tanner");
        Ok(
            "pairs: one who said nothing leaves the messages alone",
            people.SyncedBy("Rook Tanner", plugin.HomeWorld).Length > 0 && plugin.StyleStamp == before,
            plugin.StyleStamp - before
        );
        var why = Comes(902, said);
        Ok("pairs: one who did gets the icon", plugin.StyleStamp == before + 1, $"{plugin.StyleStamp - before} {why}");
        (people.ReadNearby, people.AskSync) = (near, ask);
        Frames(3);
    }

    private void TestFirstOpening()
    {
        SpinWait.SpinUntil(() => plugin.WarmedUp, 20000);
        Ok("first opening: the code is ready", plugin.WarmedUp);
        double Longest(Action open)
        {
            Frames(5);
            open();
            var most = 0.0;
            for (var i = 0; i < 8; i++)
            {
                Frames(1);
                most = Math.Max(most, plugin.Cost.LastTotal);
            }

            return most;
        }

        var took = new[]
        {
            ("picker", Longest(() => ((Picker)typeof(ChatInput).GetField("picker", Any)!.GetValue(plugin.Window.Input)!).Open())),
            ("targeting", Longest(() => plugin.Side.Show(SidePanel.Looking))),
            ("settings", Longest(() => plugin.Settings.IsOpen = true)),
            ("logs", Longest(() => plugin.Logs.OpenLogs())),
            ("long post", Longest(() => plugin.Compose.IsOpen = true)),
        };
        At("first openings: " + string.Join(", ", took.Select(t => $"{t.Item1} {t.Item2:0.0} ms")));
        (plugin.Settings.IsOpen, plugin.Logs.IsOpen, plugin.Compose.IsOpen) = (false, false, false);
        plugin.Side.Show("");
        Frames(3);
    }

    // Everything on the Performance page: what is switched off there isn't looked up any more.
    private void TestSwitchedOff()
    {
        var c = plugin.Config;
        var read = new Dictionary<string, int>();
        T Counted<T>(string what, T result)
        {
            read[what] = read.GetValueOrDefault(what) + 1;
            return result;
        }
        plugin.Watchers.Read = _ => Counted<IEnumerable<(string, string)>>("watchers", []);
        plugin.Neighbours.Read = () => Counted<IEnumerable<Neighbours.Person>>("nearby", []);
        plugin.Moodles.Running = () => true;
        plugin.Moodles.ReadNearby = () => Counted<IEnumerable<(nint, string, string)>>("moodles", []);
        plugin.Online.Read = () => Counted<IEnumerable<(string, string, Presence)>>("online", []);
        plugin.Jobs.Read = () => Counted<IEnumerable<(string, string, byte)>>("jobs", []);
        plugin.People.AskSync = (_, _) => Counted<List<nint>?>("sync", []);
        plugin.PairStats.ReadSyncs = _ => Counted<List<SyncPair>>("pairs", []);
        plugin.PairStats.ReadState = _ => "Connected";
        plugin.PairStats.ReadSelf = _ => "";
        plugin.PairStats.ReadShells = _ => [];
        plugin.PairStats.ReadBroadcasts = () => Counted("broadcasts", Broadcasts.None);
        plugin.PairStats.Mods.ReadEffects = _ => Counted<HashSet<nint>>("effects", []);
        string Ran(double seconds)
        {
            read.Clear();
            for (var until = DateTime.Now.AddSeconds(seconds); DateTime.Now < until; )
                Frames(1);
            return string.Join(", ", read.Keys.Order());
        }

        c.ListSync = false;
        (c.Watchers, c.ZoneTab, c.Moodles, c.OnlineDots, c.JobIcons, c.PairTab, c.SyncIcon, c.BarInChat, c.HideNames) = (
            true,
            true,
            true,
            true,
            true,
            true,
            true,
            true,
            false
        );
        plugin.Side.Show(SidePanel.Zone);
        var ran = Ran(4.5);
        Ok(
            "switches: all of it runs while it's on",
            new[] { "watchers", "nearby", "moodles", "online", "jobs", "sync", "pairs", "broadcasts" }.All(read.ContainsKey),
            ran
        );
        c.ListSync = true;
        (c.Watchers, c.ZoneTab, c.Moodles, c.OnlineDots, c.JobIcons, c.PairTab, c.SyncIcon, c.BarInChat) = (
            false,
            false,
            false,
            false,
            false,
            false,
            false,
            false
        );
        c.OnlineTab = false;
        Ran(1.3);
        ran = Ran(4.5);
        Ok("switches: none of it does once it's off", ran == "", ran);
        Ok(
            "switches: and the bar and side tabs take no time",
            plugin.Cost.Average(Part.ServerBar) == 0 && plugin.Cost.Average(Part.SideTabs) == 0,
            $"{plugin.Cost.Average(Part.ServerBar)} {plugin.Cost.Average(Part.SideTabs)}"
        );
        c.OnlineTab = true;
    }

    private static int Count(string text, string what) => text.Split(what).Length - 1;

    // What a quiet moment costs: an open chat, popouts and side tabs with nobody saying anything.
    private void TestCost()
    {
        Arrange();
        plugin.Settings.IsOpen = false;
        ImGui.GetIO().AddMousePosEvent(620, 100);
        var asked = 0;
        var state = OtherPlugins.State;
        OtherPlugins.State = n =>
        {
            asked++;
            return state(n);
        };
        Frames(240);
        asked = 0;
        var (frames, until) = (0, DateTime.Now.AddSeconds(2.5));
        while (DateTime.Now < until)
        {
            Frames(1);
            frames++;
        }

        OtherPlugins.State = state;

        var parts = Enum.GetValues<Part>().Where(p => p != Part.Settings).ToList();
        foreach (var p in parts.OrderByDescending(plugin.Cost.Bytes))
            if (plugin.Cost.Bytes(p) > 0 || plugin.Cost.Average(p) > 0.002)
                Console.WriteLine($"window checks: {p, -13} {plugin.Cost.Average(p):0.000} ms {plugin.Cost.Bytes(p), 7} bytes");
        Console.WriteLine($"window checks: plugins asked about {asked / (double)frames:0.0} times a frame, {frames} frames");
        var bytes = parts.Sum(plugin.Cost.Bytes);
        Ok("cost: a quiet moment leaves little to clean up", bytes is > 0 and < 90_000, $"{bytes} bytes a frame");

        // A folder on the bar is looked through for every button there.
        var alone = plugin.Cost.Bytes(Part.ChatWindow);
        var folder = BarButtons.Add(plugin.Config.Bar, new BarButton { Folder = true, Name = "More" });
        for (var i = 0; i < 12; i++)
            BarButtons.Add(plugin.Config.Bar, new BarButton { Line = "/wave" }, folder);
        for (until = DateTime.Now.AddSeconds(2.5); DateTime.Now < until; )
            Frames(1);
        var more = plugin.Cost.Bytes(Part.ChatWindow) - alone;
        Ok("cost: a full folder on the bar adds next to nothing", more < 2_000, $"{alone} and {more} more");
        plugin.Config.Bar.Remove(folder);

        string Whose(string own, string owner, ImGuiWindowFlags flags) =>
            Screens.WhoseWindow(own, owner, flags, 0x1F, ["Umbra", "Chat", "Penumbra"]);
        Ok(
            "windows outside: ours",
            Whose("Juno Farrow###MurmurPop12", "", 0) == "Murmur Pop window",
            Whose("Juno Farrow###MurmurPop12", "", 0)
        );
        var tip = Whose("##Tooltip_00", "Murmur###MurmurMain", ImGuiWindowFlags.Tooltip);
        Ok("windows outside: a tooltip of ours", tip == "Murmur Main tooltip", tip);
        var other = Whose("##Combo_00", "Penumbra v1.5", ImGuiWindowFlags.Popup);
        Ok("windows outside: another plugin's", other == "Penumbra popup", other);
        var stranger = Whose("Juno Farrow@Gilgamesh", "", 0);
        Ok("windows outside: never somebody's name", stranger == "unknown window 0000001F", stranger);
        // The fields on both sides of the one that is read, and the way from a window to the one it belongs to.
        var game = (ImGuiViewportP*)ImGui.GetMainViewport().Handle;
        ImGui.GetBackgroundDrawList(ImGui.GetMainViewport());
        Ok(
            "windows outside: read where ImGui has them",
            sizeof(ImGuiViewport) == (int)((byte*)&game->Idx - (byte*)game)
                && game->Idx == 0
                && ImGui.GetFrameCount() - game->LastFrameActive is >= 0 and < 2
                && game->Window is null
                && game->DrawListsLastFrame_0 == ImGui.GetFrameCount()
                && game->LastPos == ImGui.GetMainViewport().Pos,
            $"{game->Idx} {game->LastFrameActive} {(nint)game->Window} {game->DrawListsLastFrame_0} {ImGui.GetFrameCount()}"
        );
        // The button for settings has one.
        var spot = plugin.Window.At + new System.Numerics.Vector2(18, plugin.Window.Height - 18);
        ImGui.GetIO().AddMousePosEvent(spot.X, spot.Y);
        Frames(6);
        var owners = "";
        ref var each = ref ImGui.GetCurrentContext().Handle->Windows;
        for (var i = 0; i < each.Size; i++)
            if (each[i].Handle is var one && one->Flags.HasFlag(ImGuiWindowFlags.Tooltip) && one->Active != 0)
                owners += System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)Screens.Owner(one)->Name);
        Ok("windows outside: a tooltip belongs to what it's over", owners == "Murmur###MurmurMain", owners);
        List<string> roots = [];
        ref var windows = ref ImGui.GetCurrentContext().Handle->Windows;
        for (var i = 0; i < windows.Size; i++)
            if (windows[i].Handle->RootWindowPopupTree is not null)
                roots.Add(System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)windows[i].Handle->RootWindowPopupTree->Name)!);
        Ok(
            "windows outside: and whose they are",
            roots.Count > 2 && roots.Contains("Murmur###MurmurMain"),
            string.Join(", ", roots.Distinct())
        );
        Ok("windows outside: none in a test", Screens.Outside([]) == "", Screens.Outside([]));
    }
}
