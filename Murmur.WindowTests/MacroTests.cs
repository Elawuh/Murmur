using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void Paste(string text)
    {
        foreach (var c in text)
            ImGui.GetIO().AddInputCharacter(c);
        Frames(3);
    }

    private bool Taken(Vector2 at)
    {
        ImGui.GetIO().AddMousePosEvent(at.X, at.Y);
        Frames(3);
        return ImGui.GetIO().WantCaptureMouse;
    }

    private void TestMacros()
    {
        var w = plugin.Window;
        plugin.Store.Clear();
        w.Open(Convs.Alerts);
        foreach (var l in new[] { "tether on yellow", "-------", "-------", "　D3　　D4", "【Towers】 CW", "same", "same" })
            Say(XivChatType.Echo, "", l);
        Frames(3);
        var seen = Paint.Letters().Replace("\n", "").Replace("\r", "");
        Ok("macro: two lines drawn after each other stay two", seen.Contains("--------------D3") && seen.Contains("same2"), seen);
        Ok("macro: lines with wide spaces are there", seen.Contains("D3") && seen.Contains("Towers"), seen);

        plugin.Store.Clear();
        // Padded by hand in the game. The bars are under each other there.
        string[] table =
        [
            "　D3　　　D4　　|a　　　MT  D4",
            "　　　MT　　　　  |b　　D3　　　H2",
            "　　D1　D2　　　|c　　H1　　　D2",
            "　　　 ST　　　　  |d　　　D1   ST",
            "　H1　　　H2　　|e",
        ];
        foreach (var l in table)
            Say(XivChatType.Echo, "", l);
        Frames(3);
        var bars = "abcde".Select(c => LineOf("|" + c).X).ToList();
        Ok("macro: columns are straight", bars.Max() - bars.Min() <= Draw.Px(1.5f), string.Join(" ", bars));
        plugin.Store.Clear();
        foreach (
            var l in new[]
            {
                "■ Vamp Stomp ーーー ■ Aetherletting ーーーー",
                "　D3　　　D4　　｜　　　MT  D4",
                "　　　MT　　　　  ｜　　D3　　　H2",
                "　　D1　D2　　　｜　　H1　　　D2 ",
                "　　　 ST　　　　  ｜　　　D1   ST",
                "　H1　　　H2　　｜",
                "【Protean Baits】　　　　〇  〇",
                "　※ Towers-relative　　D  ★  H",
                "　　　　　　　　　　　  〇 　T　 〇",
                "　https://example.com　　here",
            }
        )
            Say(XivChatType.Echo, "", l);
        Frames(3);
        Shot("94-macro-columns");

        w.Open(Convs.Home);
        w.Input.SetTarget(Target.Say);
        Clear();
        sent.Clear();
        Paste("/e ■ Vamp Stomp ーーー\n/e　D3　　D4\n/e【1st set】MT\n");
        Ok("macro: each pasted line is one to send", w.Input.Parts().Count == 3, string.Join(" | ", w.Input.Parts()));
        for (var i = 0; i < 3; i++)
        {
            Press(ImGuiKey.Enter);
            Frames(3);
        }

        Ok(
            "macro: and goes by itself, with a space after the command",
            sent is ["/e ■ Vamp Stomp ーーー", "/e 　D3　　D4", "/e 【1st set】MT"],
            string.Join(" | ", sent)
        );
        Clear();
        Paste("/p first\n/p second");
        Ok("macro: for a channel as well", w.Input.Parts() is ["/p first", "/p second"], string.Join(" | ", w.Input.Parts()));
        Clear();
        Paste("two\nlines");
        Ok("macro: other text still becomes one line", w.Input.Parts() is ["two lines"], string.Join(" | ", w.Input.Parts()));
        Clear();
        w.Input.SetTarget(Target.Say);
    }

    private void TestLinedUp()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 220));
        ImGui.SetWindowSize(w.WindowName, new Vector2(400, 285));
        plugin.Store.Clear();
        w.Open(Convs.Home);
        Say(XivChatType.Say, "Juno Farrow", "firstone");
        Say(XivChatType.Say, "Juno Farrow", "secondone");
        Say(XivChatType.Say, "Juno Farrow", "wordy wordy wordy wordy wordy wordy wordy wordy lastword");
        Frames(4);
        float X(string s) => LineOf(s).X;
        Ok("lined up: not unless you want it", X("secondone") < X("firstone") - 30, X("secondone"));
        c.LineUp = true;
        plugin.Save();
        Frames(4);
        Ok(
            "lined up: the next message starts below the first",
            Math.Abs(X("secondone") - X("firstone")) < 3,
            $"{X("secondone")} {X("firstone")}"
        );
        Ok("lined up: a long one goes on there", X("lastword") > X("firstone") - 3, X("lastword"));
        ClickOn(LineOf("JunoFarrow").X + 6, LineOf("JunoFarrow").Y + 6);
        Frames(3);
        Ok("lined up: the name can still be clicked", Paint.Letters().Contains("Sendatell"), Paint.Letters());
        ClickOn(850, 20);
        ImGui.SetWindowSize(w.WindowName, new Vector2(290, 285));
        plugin.Store.Clear();
        Say(XivChatType.Party, "Bartholomew Featherstonehaugh", "firstone");
        Frames(4);
        Ok(
            "lined up: a long name gets a line of its own",
            LineOf("firstone").Y > LineOf("Bartholomew").Y + 10 && X("firstone") < X("Bartholomew") + 30,
            $"{LineOf("firstone")} {LineOf("Bartholomew")}"
        );
        Shot("84-long-name");
        ImGui.SetWindowSize(w.WindowName, new Vector2(400, 285));
        c.LineUp = false;
        plugin.Save();
        Frames(3);
    }

    private void TestClickThrough()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        plugin.Store.Clear();
        w.Open(Convs.Home);
        w.TogglePop(Convs.Party);
        Say(XivChatType.Party, "Juno Farrow", "stack here");
        Frames(6);
        var pop = ((System.Collections.IEnumerable)typeof(Panels).GetField("windows", Any)!.GetValue(plugin.Panels)!)
            .Cast<object>()
            .Select(o => (PanelWindow)o.GetType().GetProperty("Value")!.GetValue(o)!)
            .First(p => p.Dock.Find(Convs.Party) is not null);
        pop.Place(new Vector2(560, 60), new Vector2(280, 220));
        Frames(4);
        var (main, other) = (w.At + new Vector2(200, 130), pop.At + (pop.DrawnSize / 2));
        Ok("through: the mouse is Murmur's at first", Taken(main) && Taken(other));
        pop.Dock.ClickThrough = true;
        Frames(3);
        Ok("through: then the game's, in that window", !Taken(other) && !Taken(pop.At + new Vector2(20, 10)));
        Ok("through: and not in the others", Taken(main));
        Ok("through: the edges let it by too", !Taken(pop.At + pop.DrawnSize - Vector2.One) && !Taken(pop.At + new Vector2(1, 60)));
        var (at, side) = ((Vector2, float))typeof(PanelWindow).GetField("through", Any)!.GetValue(pop)!;
        var middle = at + new Vector2(side / 2);
        Ok("through: the button still takes it", Taken(middle));
        Taken(other);
        ImGui.GetIO().AddMouseButtonEvent(1, true);
        Frames(2);
        Ok("through: not while the camera is turned across it", !Taken(middle));
        ImGui.GetIO().AddMouseButtonEvent(1, false);
        Frames(2);
        Shot("85-through");
        ClickOn(middle.X, middle.Y);
        Ok("through: one click on it and the mouse is back", !pop.Dock.ClickThrough && Taken(other));
        c.ClickThroughAll(true);
        Frames(3);
        Ok("through: every window at once", !Taken(main) && !Taken(other));
        ClickOn(main.X, main.Y);
        w.Input.Focus();
        Frames(3);
        Type("hi");
        Ok("through: typing still works", Text() == "hi", Text());
        Clear();
        typeof(Murmur.Plugin).GetMethod("OnCommand", Any)!.Invoke(plugin, ["through"]);
        Frames(3);
        Ok("through: the command stops it everywhere", !c.ClickThrough && Taken(main) && Taken(other));
        w.TogglePop(Convs.Party);
        Frames(3);
    }
}
