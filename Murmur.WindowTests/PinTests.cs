using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Store;

public sealed unsafe partial class WindowTests
{
    private void TestPins()
    {
        var (w, config, store) = (plugin.Window, plugin.Config, plugin.Store);
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 220));
        ImGui.SetWindowSize(w.WindowName, new Vector2(400, 285));
        store.Clear();
        w.Open(Convs.Alerts);
        store.Add(
            new ChatMessage
            {
                Time = DateTime.Now.AddMinutes(-2),
                Type = XivChatType.Echo,
                Conv = Convs.Alerts,
                Name = "",
                World = "",
                Body = "from before"u8.ToArray(),
                Text = "from before",
            }
        );
        for (var i = 1; i <= 15; i++)
            Say(XivChatType.Echo, "", $"macro line {i}　　MT　　OT");
        Say(XivChatType.Say, "Juno Farrow", "in between");
        Frames(3);

        // The menu is taller than what is left of the small test window below the chat.
        void Choose(int line, string what)
        {
            w.OpenMessage(store.Get(Convs.Alerts)[line]);
            Frames(3);
            if (!what.StartsWith("Unpin"))
                Inside("Pin");
            var at = LineOf(what);
            ClickOn(at.X + 6, at.Y + 8);
            Frames(8);
        }

        w.OpenMessage(store.Get(Convs.Alerts)[5]);
        Frames(3);
        Inside("Pin");
        Shot("89-pin-menu");
        Ok("pins: a whole macro is offered", Paint.Letters().Contains("All15lines"), Paint.Letters());
        Press(ImGuiKey.Escape);
        Choose(5, "All15lines");
        var pins = store.Get(Convs.Pinned);
        Ok(
            "pins: all its lines, in order, and nothing else",
            pins.Count == 15 && pins[0].Text.StartsWith("macro line 1　") && pins[14].Text.StartsWith("macro line 15"),
            string.Join("|", pins.Select(p => p.Text))
        );
        var dock = config.Docks.Find(d => d.Find(Convs.Pinned) is not null);
        Ok("pins: in a window of their own", config.Popouts.Contains(Convs.Pinned) && dock is { ClickThrough: true });
        ImGui.GetIO().AddMousePosEvent(20, 20);
        Frames(4);
        Shot("90-pinned");
        var seen = Paint.Letters();
        Ok("pins: all in sight", seen.Contains("macroline1MTOT") || seen.Split("macroline15").Length > 2, seen);
        var name = "Murmur###MurmurPop" + dock!.Id;
        var there = ImGuiP.FindWindowByName(name);
        var (at, size) = (there.Pos, there.Size);
        Ok("pins: and clicks go through", !Taken(at + (size / 2)));
        Say(XivChatType.Echo, "", "something new");
        Frames(3);
        Ok("pins: new messages stay out", store.Get(Convs.Pinned).Count == 15);

        Choose(5, "Unpin");
        Ok("pins: one can go", store.Get(Convs.Pinned).Count == 14);
        Choose(0, "Thismessage");
        Ok("pins: and one be added where it belongs", store.Get(Convs.Pinned) is { Count: 15 } p && p[0].Text == "from before");

        Choose(6, "Unpineverything");
        Ok("pins: gone", store.Get(Convs.Pinned).Count == 0 && plugin.Panels.For(Convs.Pinned) is null);
        Ok("pins: nothing left on the screen", !Paint.Letters().Replace("Pinned.Its", "").Contains("Pinned"), Paint.Letters());
        Choose(16, "Thismessage");
        there = ImGuiP.FindWindowByName(name);
        Ok("pins: back in the same place", there.Pos == at && dock.ClickThrough && !there.Hidden, there.Pos + " " + at);
        Shot("91-pinned-again");

        // Picked one by one, with the same line twice among them.
        w.UnpinAll();
        plugin.Config.CollapseRepeats = true;
        Say(XivChatType.Echo, "", "twice");
        Say(XivChatType.Echo, "", "twice");
        Frames(3);
        var line = LineOf("macroline14");
        ClickOn(line.X + 10, line.Y + 8, 1);
        Frames(3);
        Inside("Pin");
        var entry = LineOf("Chooselines");
        ClickOn(entry.X + 10, entry.Y + 8);
        Frames(3);
        foreach (var what in new[] { "somethingnew", "twice2" })
        {
            var other = LineOf(what);
            ClickOn(other.X + 10, other.Y + 8);
        }

        Shot("96-select-to-pin");
        var go = LineOf("Pin4messages");
        ClickOn(go.X + 8, go.Y + 8);
        Frames(6);
        Ok(
            "pins: several can be picked",
            store.Get(Convs.Pinned).Select(p => p.Text[..5]).SequenceEqual(["macro", "somet", "twice", "twice"]),
            string.Join("|", store.Get(Convs.Pinned).Select(p => p.Text))
        );
        w.UnpinAll();
        Choose(16, "Thismessage");
        dock.ClickThrough = false;
        Frames(3);
        ImGui.GetIO().AddMousePosEvent(at.X + 25, at.Y + 12);
        Frames(3);
        foreach (var down in new[] { true, false })
        {
            ImGui.GetIO().AddMouseButtonEvent(1, down);
            Frames(3);
        }

        Inside("Thiswindow");
        var slider = LineOf("Opacity");
        Shot("95-popout-opacity");
        var solid = config.Opacity;
        ClickOn(slider.X - 30, slider.Y + 8);
        Frames(3);
        Ok(
            "opacity: one popout has its own",
            dock.Opacity < 0.5f && config.Opacity == solid && Paint.Letters().Contains("Sameopacityastherest"),
            dock.Opacity + " " + Paint.Letters()
        );
        Shot("95b-popout-opacity");
        var same = LineOf("Sameopacity");
        ClickOn(same.X + 6, same.Y + 8);
        Ok("opacity: and can follow the rest again", dock.Opacity is null, dock.Opacity);
        Press(ImGuiKey.Escape);
        Frames(3);
        w.ClosePop(Convs.Pinned);
        Frames(3);
        Ok("pins: closing it unpins", store.Get(Convs.Pinned).Count == 0 && config.Popouts.Contains(Convs.Pinned));
        Choose(16, "Thismessage");
        w.TogglePop(Convs.Pinned);
        Frames(4);
        w.Open(Convs.Pinned);
        Frames(4);
        Ok("pins: can be a tab as well", w.View == Convs.Pinned && Paint.Letters().Contains("Pinned"), w.View);
        Shot("92-pinned-tab");
        w.UnpinAll();
        Frames(3);
        Ok("pins: which goes with the last one", w.View == Convs.Home);
        store.Clear();
        w.Open(Convs.Home);
        Frames(3);
    }
}
