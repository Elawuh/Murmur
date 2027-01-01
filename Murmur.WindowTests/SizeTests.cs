using System.Numerics;
using System.Runtime.InteropServices;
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

        plugin.Config.Commands.Add(new CustomCommand { Name = "sayhey", Text = "hello there\n/wave" });
        plugin.ActionEditor.Open();
        Frames(6);
        Shot("4b-actions");
        Fits("the actions fit", "x###MurmurSettings");
        plugin.ActionEditor.New(true);
        Frames(4);
        Shot("4c-macros");
        plugin.ActionEditor.NewButton("/wave");
        Frames(4);
        Shot("4d-buttons");
        plugin.ActionEditor.IsOpen = false;
        plugin.Config.Commands.Clear();
        plugin.Config.Bar.Clear();
        Frames(3);

        plugin.Settings.IsOpen = true;
        List<(string, float)> over = [];
        Frames(4);
        Fits("settings first open on the screen", "x###MurmurSettings");
        foreach (var chapter in plugin.Settings.Chapters)
        {
            var page = chapter.Name;
            SettingsPage(chapter.Topics[0].Name);
            plugin.Config.FoldedSettings.Clear();
            ImGui.SetWindowPos("x###MurmurSettings", new Vector2(10, 10));
            Frames(2);
            Shot("5-" + page);
            Fits("settings fit: " + page, "x###MurmurSettings");
            var was = ImGuiP.FindWindowByName("x###MurmurSettings").Size;
            ImGui.SetWindowSize("x###MurmurSettings", Vector2.One);
            Frames(4);
            over.Add((page, Inside(page).ScrollMax.X));
            Shot("5-small-" + page);
            ImGui.SetWindowSize("x###MurmurSettings", was);
            Frames(4);
        }
        Ok("sizes: wide pages scroll sideways when small", over.Exists(p => p.Item2 > 0), string.Join(" ", over));
        ImGui.SetWindowSize("x###MurmurSettings", Vector2.One);
        Frames(4);
        Fits("settings fit when small", "x###MurmurSettings");
        Shot("5-small");
        var inside = Inside("More");
        Ok("sizes: small settings scroll", inside.ScrollMax.Y > 0, inside.ScrollMax);
        ImGui.SetWindowSize("x###MurmurSettings", new Vector2(9999));
        Frames(4);
        Fits("settings fit when as big as they go", "x###MurmurSettings");
        Ok(
            "sizes: and the page fills them",
            Inside("More").Size.Y > ImGuiP.FindWindowByName("x###MurmurSettings").Size.Y * 0.6f,
            Inside("More").Size
        );
        Shot("5-big");
        plugin.Settings.IsOpen = false;
        w.InDuty = () => true;
        Frames(8);
        Shot("6-duty");
        Ok("sizes: the small chat has its own size", Math.Abs(w.Height - Murmur.UI.Draw.Px(150)) < 2, (w.Height, Murmur.UI.Draw.Px(150)));
        Fits("the small chat is on the screen", Main);

        ImGuiWindowPtr Inside(string page)
        {
            var windows = ImGui.GetCurrentContext().Windows;
            for (var i = 0; i < windows.Size; i++)
                if (
                    windows[i].WasActive
                    && Marshal.PtrToStringUTF8((nint)windows[i].Name) is { } n
                    && n.Contains("MurmurSettings/page" + page)
                )
                    return windows[i];
            throw new InvalidOperationException("no page");
        }

        void Fits(string what, string name)
        {
            var window = ImGuiP.FindWindowByName(name);
            var (at, size) = (window.Pos, window.Size);
            Ok($"sizes: {what}", at.X >= 0 && at.Y >= 0 && at.X + size.X <= W && at.Y + size.Y <= H, $"{name} {at} {size}");
        }
    }
}
