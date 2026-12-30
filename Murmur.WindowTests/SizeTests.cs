using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // Every window as it first opens, then as small as it goes. Run with "sizes:24:1920x1080".
    private void TakeSizes()
    {
        const string Main = "Murmur###MurmurMain",
            Juno = "Juno Farrow";
        var (w, config) = (plugin.Window, plugin.Config);
        foreach (var (title, text) in new[] { ("Ping", "42 ms"), ("Song", "Night in the Brume"), ("FPS", "60 fps"), ("Sync", "12 pairs") })
            bar.Get(title, text);
        FillChat();
        w.TogglePop(Convs.Company);
        w.Open(Convs.Home);
        Thread.Sleep(1100);
        Frames(10);
        SamplePairs();
        Frames(20);
        Shot("1-first");
        var pop = config.Docks.First(d => !d.Tells).Id;
        foreach (var name in new[] { Main, $"x###MurmurPop{pop}", "x###MurmurPoptells" })
            Fits("first opens on the screen", name);

        w.OpenPlayer(Juno, "Gilgamesh");
        Frames(4);
        Shot("2-menu");
        ClickOn(W - 3, 3);

        ImGui.SetWindowSize(Main, new Vector2(10, 10));
        ImGui.SetWindowSize($"x###MurmurPop{pop}", new Vector2(10, 10));
        ImGui.SetWindowSize("x###MurmurPoptells", new Vector2(10, 10));
        Frames(8);
        Shot("3-smallest");

        plugin.Standing.Read = () => new Standing.State(false, false, false, true);
        w.Open(Convs.Party);
        Thread.Sleep(1100);
        Frames(6);
        Shot("3-smallest-party");
        Ok("sizes: the smallest chat still has room for the name", plugin.Standing.Now.InParty && Paint.Letters().Contains("Party"));
        ImGui.SetWindowPos(Main, new Vector2(20, H - 40));
        w.KeepOnScreen();
        Frames(4);
        Fits("is brought back when bigger text pushed it off", Main);
        w.Open(Convs.Home);
        plugin.Duel.Open();
        plugin.Logs.OpenLogs();
        w.Input.Focus();
        plugin.Compose.Open();
        Frames(8);
        Shot("4-others");
        plugin.Duel.IsOpen = plugin.Logs.IsOpen = plugin.Compose.IsOpen = false;
        Frames(3);

        plugin.Settings.IsOpen = true;
        Frames(4);
        foreach (var page in new[] { "Look", "Colours", "Messages", "Alerts", "Tabs", "Players", "Integrations", "Browser", "Performance" })
        {
            SettingsPage(page);
            Shot("5-" + page);
            Fits("settings fit: " + page, "x###MurmurSettings");
        }
        plugin.Settings.IsOpen = false;
        w.InDuty = () => true;
        Frames(8);
        Shot("6-duty");
        Ok("sizes: the small chat has its own size", Math.Abs(w.Height - Murmur.UI.Draw.Px(150)) < 2, (w.Height, Murmur.UI.Draw.Px(150)));
        Fits("the small chat is on the screen", Main);

        void Fits(string what, string name)
        {
            var window = ImGuiP.FindWindowByName(name);
            var (at, size) = (window.Pos, window.Size);
            Ok($"sizes: {what}", at.X >= 0 && at.Y >= 0 && at.X + size.X <= W && at.Y + size.Y <= H, $"{name} {at} {size}");
        }
    }
}
