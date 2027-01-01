using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestHeldEnter()
    {
        var input = plugin.Window.Input;
        plugin.Compose.IsOpen = false;
        Frames(3);
        input.Focus();
        Frames(4);
        for (var i = 0; i < 24; i++)
            Type("a long story that goes on and on until it needs a few messages ");
        Frames(3);
        var (parts, before) = (input.Parts().Count, sent.Count);
        var last = typeof(Outbox).GetProperty("LastSent")!;
        ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, true);
        Frames(120);
        Ok("holding Enter doesn't send every part at once", parts > 3 && sent.Count == before + 1, $"{sent.Count - before} of {parts}");
        plugin.Config.HeldPause = 60;
        last.SetValue(plugin.Outbox, DateTime.UtcNow.AddSeconds(-30));
        Frames(60);
        Ok("the pause can be set", sent.Count == before + 1, sent.Count - before);
        plugin.Config.HeldPause = 1;
        last.SetValue(plugin.Outbox, DateTime.UtcNow.AddSeconds(-1));
        Frames(120);
        Ok("the next one goes after a second", sent.Count == before + 2, sent.Count - before);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, false);
        Frames(4);
        last.SetValue(plugin.Outbox, DateTime.UtcNow.AddSeconds(-1));
        Frames(60);
        Ok("letting go stops it and keeps the rest", sent.Count == before + 2 && input.Parts().Count == parts - 2, sent.Count - before);
        Press(ImGuiKey.Enter);
        Ok("a new press doesn't wait", sent.Count == before + 3, sent.Count - before);
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.A);
        Press(ImGuiKey.Backspace);
        Ok("and the rest can be cleared", input.Text == "", input.Text);
        Frames(3);
        plugin.Compose.Open();
        Frames(6);
        for (var i = 0; i < 24; i++)
            Type("a long story that goes on and on until it needs a few messages ");
        before = sent.Count;
        var io = ImGui.GetIO();
        foreach (var k in new[] { ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Enter })
            io.AddKeyEvent(k, true);
        Frames(60);
        Ok("long post: holding Ctrl+Enter waits too", sent.Count == before + 1, sent.Count - before);
        last.SetValue(plugin.Outbox, DateTime.UtcNow.AddSeconds(-1));
        Frames(60);
        Ok("long post: and then sends the next one", sent.Count == before + 2, sent.Count - before);
        foreach (var k in new[] { ImGuiKey.Enter, ImGuiKey.ModCtrl, ImGuiKey.LeftCtrl })
            io.AddKeyEvent(k, false);
        Frames(3);
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.A);
        Press(ImGuiKey.Backspace);
        Ok("long post: the rest can be cleared", input.Text == "", input.Text);
    }

    private void TestPerformancePage()
    {
        var state = OtherPlugins.State;
        OtherPlugins.State = n => n == "LightlessSync" ? PluginState.On : PluginState.Missing;
        Ok("performance: not measured while nobody looks", !plugin.Cost.On && plugin.Cost.Milliseconds == 0);
        SettingsPage("Performance");
        Frames(20);
        Shot("performance");
        var page = Paint.Letters();
        Ok("performance: nor on this page", !plugin.Cost.On && !page.Contains("eachframe") && !page.Contains("Measuring"), page);
        Ok("performance: sync switches show with a sync plugin on", page.Contains("Syncpairs") && page.Contains("AnimationsandVFX"), page);
        Ok("performance: no breakdown for others", !page.Contains("Breakdown") && !page.Contains("Showlog"), page);
        Ok("performance: off for others, until they turn it on", page.Contains("Profiling") && !plugin.Profiling);
        var box = LineOf("Profiling");
        ClickOn(box.X - 12, box.Y + 9);
        Frames(3);
        page = Paint.Letters();
        Ok("performance: they can", plugin.Profiling && page.Contains("Breakdown") && page.Contains("Showlog"), page);
        for (var until = DateTime.Now.AddSeconds(3); plugin.Cost.Milliseconds == 0 && DateTime.Now < until; )
            Frames(1);
        page = Paint.Letters();
        Ok("performance: says what a frame costs", page.Contains("msofeachframe") && plugin.Cost.Milliseconds > 0, page);
        Shot("performance-friend");
        Directory.CreateDirectory(Path.GetDirectoryName(plugin.CostFile)!);
        File.AppendAllText(plugin.CostFile, "");
        links.Clear();
        var show = LineOf("Showlog");
        ClickOn(show.X + 5, show.Y + 6);
        Ok("performance: and show the log to send it", links.SequenceEqual([plugin.CostFile]), string.Join(" ", links));
        links.Clear();
        ClickOn(box.X - 12, box.Y + 9);
        Frames(3);
        page = Paint.Letters();
        Ok("performance: and off again", !plugin.Profiling && !plugin.Cost.On && !page.Contains("Breakdown"), page);
        plugin.Config.Profiling = null;
        plugin.ForDevs = true;
        Frames(3);
        Ok("performance: a switch for profiling", Paint.Letters().Contains("Profiling"));
        plugin.Settings.IsOpen = false;
        Frames(20);
        Ok("performance: always measured for me", plugin.Cost.On);
        plugin.Config.Profiling = false;
        Frames(3);
        SettingsPage("Performance", true);
        Frames(3);
        page = Paint.Letters();
        Ok("performance: unless it is switched off, on this page too", !plugin.Cost.On && !page.Contains("Breakdown"), page);
        plugin.Config.Profiling = true;
        SettingsPage("Performance", true);
        var node = LineOf("Breakdown");
        ClickOn(node.X + 8, node.Y + 9);
        var shown = 0;
        for (var i = 0; i < 10; i++)
        {
            Frames(1);
            shown += Paint.Letters().Contains("Restofthechatwindow") ? 1 : 0;
        }

        Ok("performance: the breakdown stays open", shown == 10, shown);
        for (var until = DateTime.Now.AddSeconds(3); plugin.Cost.Milliseconds == 0 && DateTime.Now < until; )
            Frames(1);
        Shot("performance-breakdown");
        page = Paint.Letters();
        Ok("performance: breakdown for me", page.Contains("Restofthechatwindow") && page.Contains("Average"), page);
        Ok(
            "performance: the session",
            page.Contains("Slowestthissession") && page.Contains("Slowframesthissession") && page.Contains("Session"),
            page
        );
        Ok(
            "performance: says what the colours are",
            page.Contains("Popoutsandpills") && page.Contains("Checksandsaving") && page.Contains("Other"),
            page
        );
        var under = LineOf("Resetsession");
        ImGui.GetIO().AddMousePosEvent(under.X + 440, under.Y + 70);
        Frames(3);
        Shot("performance-pointed");
        for (var i = 0; i < 4; i++)
        {
            ImGui.GetIO().AddMousePosEvent(under.X + 520, under.Y + 200);
            ImGui.GetIO().AddMouseWheelEvent(0, -1);
            Frames(2);
        }

        Shot("performance-rest");
        page = Paint.Letters();
        Ok("performance: and what isn't drawing", page.Contains("Behindthescenes") && page.Contains("Friends,jobs,hair,party"), page);
        Ok("performance: who is online has its own line", page.Contains("Whoisonline") && plugin.Cost.Average(Part.WhoIsOnline) > 0, page);
        for (var i = 0; i < 4; i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, 5);
            Frames(2);
        }

        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(2);
        var parts = Enum.GetValues<Part>().Where(p => p != Part.Settings).ToList();
        Ok(
            "performance: the parts are the total",
            Math.Abs(parts.Sum(plugin.Cost.Average) - plugin.Cost.Milliseconds) < 0.0001,
            plugin.Cost.Milliseconds
        );
        Ok(
            "performance: what is drawn is measured",
            new[] { Part.Messages, Part.TextBox, Part.Tabs, Part.ChatWindow, Part.Rest }.All(p => plugin.Cost.Average(p) > 0),
            string.Join(", ", parts.Select(p => $"{p} {plugin.Cost.Average(p):0.000}"))
        );
        var folder = Directory.CreateTempSubdirectory("murmur-cost").FullName;
        var file = Path.Combine(folder, "performance.txt");
        var log = new CostLog(plugin.Cost, file, () => "two popouts", () => "Murmur 1.2.3");
        for (var i = 0; i < 10; i++)
            log.Frame(true);
        for (var until = DateTime.Now.AddSeconds(3); !File.Exists(file) && DateTime.Now < until; )
            Thread.Sleep(20);
        Thread.Sleep(50);
        // A busy PC can have made the last frame a slow one, which is written down too.
        var written = File.ReadAllLines(file).Where(l => !l.Contains(" slow ")).ToArray();
        Ok(
            "performance: written down every ten seconds",
            written.Length == 2
                && written[0].EndsWith("setup Murmur 1.2.3")
                && written[1].Contains(" average ")
                && written[1].Contains("Messages ")
                && written[1].EndsWith("two popouts"),
            string.Join(" / ", written)
        );
        Ok(
            "performance: a long one keeps its newer half, and the setup of it",
            CostLog.NewerHalf(["1 setup a", "2 average", "3 setup b", "4 average", "5 long", "6 average", "7 average", "8 average"])
                is var half
                && string.Join("|", half) == "3 setup b|5 long|6 average|7 average|8 average",
            string.Join("|", half)
        );
        Directory.Delete(folder, true);
        (plugin.ForDevs, plugin.Config.Profiling) = (false, null);
        OtherPlugins.State = _ => PluginState.Off;
        Frames(3);
        page = Paint.Letters();
        Ok("performance: and not without", !page.Contains("AnimationsandVFX") && page.Contains("Nearbyplayers"), page);
        OtherPlugins.State = state;
        Frames(2);
    }
}
