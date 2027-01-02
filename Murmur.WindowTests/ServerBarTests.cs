using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Murmur;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private readonly ServerBarFake bar = new();

    private void TestServerBar()
    {
        const string Juno = "Juno Farrow";
        var (w, config) = (plugin.Window, plugin.Config);
        List<DtrInteractionEvent> clicks = [];
        plugin.Side.Show("");
        w.Open(Convs.Home);
        config.Clock24 = true;
        Say(XivChatType.Say, Juno, "evening all");
        var bare = plugin.ServerBar.Height();
        Add("Ping", "42 ms", "Tokyo").OnClick = clicks.Add;
        var song = Add("Orchestrion", new SeStringBuilder().AddUiForeground("Night in the Brume", 45).Build(), "");
        Add("FPS Display", "60 fps", "").OnClick = _ => throw new InvalidOperationException("broken");
        var quiet = Add("Quiet", "nothing to say", "");
        quiet.Shown = false;
        var hidden = Add("Hidden", "not on the bar", "");
        hidden.UserHidden = true;
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(6);
        Shot("99-bar");
        var page = Paint.Letters();
        Ok("bar: other plugins' entries are below the box", page.Contains("42ms") && page.Contains("NightintheBrume"), page);
        // The minute can change in between.
        var times = new[] { 0, -1 }.Select(m => WorldClock.Read(ClockKind.Local, DateTime.UtcNow.AddMinutes(m), true));
        Ok("bar: with the time", bare > 0 && times.Any(page.Contains), page);
        Ok("bar: not what is hidden there", !page.Contains("nothingtosay") && !page.Contains("notonthebar"), page);

        var ping = LineOf("42ms");
        ImGui.GetIO().AddMousePosEvent(ping.X + 8, ping.Y + 7);
        Frames(4);
        Shot("99-bar-tip");
        Ok("bar: the tooltip comes along", Paint.Letters().Contains("Tokyo"), Paint.Letters());
        ClickOn(ping.X + 8, ping.Y + 7);
        ClickOn(ping.X + 8, ping.Y + 7, 1);
        Ok(
            "bar: clicks reach the plugin",
            clicks.Select(c => c.ClickType).SequenceEqual([MouseClickType.Left, MouseClickType.Right]),
            string.Join(",", clicks.Select(c => c.ClickType))
        );
        var fps = LineOf("60fps");
        ClickOn(fps.X + 8, fps.Y + 7);
        Ok("bar: a plugin's mistake stays its own", w.IsOpen && errors.Count == 0, string.Join("\n", errors));

        var time = LineOf(WorldClock.Read(ClockKind.Local, DateTime.UtcNow, true) + "LT");
        ClickOn(time.X + 8, time.Y + 7);
        Ok("bar: a click switches the time", config.BarClock == ClockKind.Server, config.BarClock);
        config.BarClock = ClockKind.Local;

        for (var i = 1; i <= 8; i++)
            Add($"Extra {i}", $"extra number {i}", "");
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(4);
        Shot("99-bar-many");
        Ok("bar: what doesn't fit is counted", !Paint.Letters().Contains("extranumber8"), Paint.Letters());
        var more = LineOf("+");
        ClickOn(more.X + 6, more.Y + 7);
        Frames(3);
        Shot("99-bar-more");
        Ok("bar: and a click lists it", Paint.Letters().Contains("extranumber8"), Paint.Letters());
        Press(ImGuiKey.Escape);
        Frames(3);
        bar.All.RemoveAll(e => e.Title.StartsWith("Extra"));

        song.Text = $"for {Juno}";
        plugin.HideNames(true);
        Frames(4);
        Shot("99-bar-names");
        Ok("bar: names are hidden here too", !Paint.Letters().Contains("Juno"), Paint.Letters());
        plugin.HideNames(false);

        config.BarEntries["Hidden"] = true;
        config.BarEntries["Ping"] = false;
        Frames(4);
        page = Paint.Letters();
        Ok("bar: each can be picked for here alone", page.Contains("notonthebar") && !page.Contains("42ms"), page);
        plugin.Settings.IsOpen = true;
        Frames(4);
        SettingsPage("Window");
        ImGui.GetIO().AddMousePosEvent(300, 300);
        Frames(2);
        ImGui.GetIO().AddMouseWheelEvent(0, -30);
        Frames(4);
        Shot("99-bar-settings");
        Ok("bar: the settings list them", Paint.Letters().Contains("Orchestrion"), Paint.Letters());
        plugin.Settings.IsOpen = false;
        config.InDutyLayout = true;
        Ok("bar: not in the small chat", plugin.ServerBar.Height() == 0);
        config.InDutyLayout = false;
        bar.All.Clear();
        config.BarTime = false;
        Ok("bar: no empty row", plugin.ServerBar.Height() == 0);
        config.BarTime = true;
        Frames(2);

        ServerBarFake.Entry Add(string title, SeString text, string tip)
        {
            var made = (ServerBarFake.Entry)bar.Get(title, text);
            made.Tooltip = tip;
            return made;
        }
    }
}
