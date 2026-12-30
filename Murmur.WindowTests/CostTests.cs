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
