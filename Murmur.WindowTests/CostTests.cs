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
        written = 0;
        for (var i = 0; i < 5; i++)
            plugin.SavePlaces();
        Ok("saving: not in the middle of a click", written == 0, written);
        until = DateTime.Now.AddSeconds(1.3);
        while (DateTime.Now < until)
            Frames(1);
        Ok("saving: five changes are written once", written == 1, written);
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
        Ran(1.3);
        ran = Ran(4.5);
        Ok("switches: none of it does once it's off", ran == "", ran);
        Ok(
            "switches: and the bar and side tabs take no time",
            plugin.Cost.Average(Part.ServerBar) == 0 && plugin.Cost.Average(Part.SideTabs) == 0,
            $"{plugin.Cost.Average(Part.ServerBar)} {plugin.Cost.Average(Part.SideTabs)}"
        );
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
    }
}
