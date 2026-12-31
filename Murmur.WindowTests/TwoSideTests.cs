using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestTwoSides()
    {
        var (w, c, side, read) = (plugin.Window, plugin.Config, plugin.Side, plugin.Neighbours.Read);
        var (locked, watch, look) = (c.Locked, c.Watchers, plugin.Watchers.Read);
        var io = ImGui.GetIO();
        plugin.Neighbours.Read = () =>
            Enumerable.Range(1, 40).Select(i => new Murmur.Game.Neighbours.Person("Extra " + (char)('A' + (i % 26)), plugin.HomeWorld, i));
        void Settle(double seconds = 1.2)
        {
            for (var until = DateTime.Now.AddSeconds(seconds); DateTime.Now < until; )
                Frames(1);
        }

        string Too() => string.Join("+", c.SideToo);
        string Seen() => Paint.Letters().Replace("\n", " ");
        (c.Locked, c.Watchers, c.SideWidth, c.SideHeight) = (false, true, 200, 0);
        c.SideSizes.Clear();
        w.Open(Convs.Home);
        side.Show("");
        side.Show(SidePanel.Zone);
        Settle();
        var at = side.Drawn.At;
        var eye = at + new Vector2(13, 26);
        io.AddKeyEvent(ImGuiKey.LeftShift, true);
        io.AddKeyEvent(ImGuiKey.ModShift, true);
        ClickOn(eye.X, eye.Y);
        io.AddKeyEvent(ImGuiKey.ModShift, false);
        io.AddKeyEvent(ImGuiKey.LeftShift, false);
        io.AddMousePosEvent(5, 5);
        Frames(4);
        Shot("99d-two-sides");
        var seen = Seen();
        Ok(
            "two side tabs: both open with Shift",
            (c.SideTab, Too()) == (SidePanel.Zone, SidePanel.Looking) && seen.Contains("Aroundyou") && seen.Contains("Lookingatyou"),
            seen
        );
        Ok("two side tabs: in the order of the tabs", LineOf("Aroundyou").Y > LineOf("Lookingatyou").Y + 30, LineOf("Lookingatyou"));
        Ok("two side tabs: both count as open", side.Shows(SidePanel.Zone) && side.Shows(SidePanel.Looking));
        Ok("two side tabs: together no taller than the chat", side.Drawn.Size.Y <= w.Height + 1, side.Drawn.Size);
        ClickOn(eye.X, eye.Y);
        Ok("two side tabs: a click closes that one", (side.Tab, Too()) == (SidePanel.Zone, ""), c.SideTab + Too());
        ClickOn(eye.X, eye.Y);
        Ok("two side tabs: without Shift it takes the other's place", (side.Tab, Too()) == (SidePanel.Looking, ""), c.SideTab);
        ClickOn(eye.X, eye.Y);
        side.Show(SidePanel.Zone);
        Frames(3);
        io.AddMousePosEvent(eye.X, eye.Y);
        Frames(2);
        io.AddMouseButtonEvent(1, true);
        Frames(1);
        io.AddMouseButtonEvent(1, false);
        Frames(4);
        Shot("99e-two-sides-menu");
        var below = LineOf("Openaswell");
        ClickOn(below.X + 6, below.Y + 6);
        Frames(3);
        Ok("two side tabs: or from the menu", (c.SideTab, Too()) == (SidePanel.Zone, SidePanel.Looking), c.SideTab + Too());

        // Two long ones, so that they have to share.
        plugin.Watchers.Read = _ => Enumerable.Range(1, 14).Select(i => ("Someone " + (char)('A' + i), plugin.HomeWorld));
        Settle();
        io.AddMousePosEvent(5, 5);
        Frames(3);
        var middle = LineOf("Aroundyou").Y;
        Shot("99f-two-sides-full");
        Ok("two side tabs: half each when both are long", Math.Abs(middle - at.Y - (w.Height / 2)) < 20, $"{middle - at.Y} of {w.Height}");
        var line = new Vector2(at.X + 120, at.Y + (side.Drawn.Size.Y / 2) - 2);
        io.AddMousePosEvent(line.X, line.Y);
        Frames(2);
        io.AddMouseButtonEvent(0, true);
        Frames(2);
        io.AddMousePosEvent(line.X, line.Y - 30);
        Frames(2);
        io.AddMousePosEvent(line.X, line.Y - 60);
        Frames(2);
        io.AddMouseButtonEvent(0, false);
        Frames(3);
        Ok("two side tabs: the line between them moves", Math.Abs(middle - LineOf("Aroundyou").Y - 60) < 8, LineOf("Aroundyou"));
        Ok("two side tabs: together they have a size of their own", c.SideSizes.Keys.SequenceEqual(["looking+zone"]), c.SideSizes.Count);
        void Pull(Vector2 from, params Vector2[] through)
        {
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            foreach (var p in through)
            {
                io.AddMousePosEvent(p.X, p.Y);
                Frames(3);
            }

            io.AddMouseButtonEvent(0, false);
            Frames(3);
        }

        Pull(eye, eye + new Vector2(0, 20), eye + new Vector2(0, 50));
        Shot("99g-side-order");
        Ok(
            "side order: dragged below the other",
            c.SideOrder.IndexOf(SidePanel.Looking) > c.SideOrder.IndexOf(SidePanel.Zone),
            string.Join(" ", c.SideOrder)
        );
        Ok("side order: the open lists follow", LineOf("Lookingatyou").Y > LineOf("Aroundyou").Y + 60, LineOf("Lookingatyou"));
        Ok("side order: letting go doesn't close it", side.IsOpened(SidePanel.Looking) && side.IsOpened(SidePanel.Zone));
        var order = c.SideOrder.ToList();
        Pull(eye, eye + new Vector2(0, 50), eye + new Vector2(-300, -150));
        Ok("side order: dragged out it is a popout", plugin.IsPopped(Convs.Around), string.Join(" ", c.SideOrder));
        Ok("side order: and what it passed stays", c.SideOrder.SequenceEqual(order), string.Join(" ", c.SideOrder));
        plugin.Window.TogglePop(Convs.Around);
        Frames(4);
        c.SideOrder.Clear();
        side.Show(SidePanel.Zone);
        side.ShowToo(SidePanel.Looking);
        Frames(3);
        var ask = plugin.People.AskSync;
        plugin.People.AskSync = (_, _) => [];
        for (var until = DateTime.Now.AddSeconds(4); !side.HasPairs && DateTime.Now < until; )
            Frames(1);
        side.ShowToo(SidePanel.Pairs);
        Settle(0.5);
        Shot("99h-three-sides");
        var (one, two, three) = (LineOf("Lookingatyou").Y, LineOf("Aroundyou").Y, LineOf("Pairs").Y);
        Ok(
            "three side tabs: all open together",
            side.IsOpened(SidePanel.Pairs) && side.IsOpened(SidePanel.Zone) && side.IsOpened(SidePanel.Looking) && Seen().Contains("Pairs"),
            c.SideTab + "+" + Too()
        );
        Ok("three side tabs: under one another", two > one + 55 && three > two + 55, $"{one} {two} {three}");
        Ok("three side tabs: inside the panel", three < at.Y + side.Drawn.Size.Y - 20, $"{three} {side.Drawn}");
        Pull(new Vector2(at.X + 120, two - 10), new Vector2(at.X + 120, two + 10), new Vector2(at.X + 120, two + 20));
        var moved = LineOf("Aroundyou").Y;
        Ok(
            "three side tabs: a line moves only the two beside it",
            Math.Abs(moved - two - 30) < 8 && Math.Abs(LineOf("Pairs").Y - three) < 3,
            $"{two} to {moved}, {three} to {LineOf("Pairs").Y}"
        );
        side.Show("");
        side.Show(SidePanel.Zone);
        side.ShowToo(SidePanel.Looking);
        plugin.People.AskSync = ask;
        for (var until = DateTime.Now.AddSeconds(4); side.HasPairs && DateTime.Now < until; )
            Frames(1);
        Frames(3);
        c.SideSizes["looking+zone"].Tall = 100;
        Frames(3);
        Ok("two side tabs: room for both when it's short", side.Drawn.Size.Y >= 149, side.Drawn.Size);
        c.ZoneTab = false;
        Frames(3);
        Ok("two side tabs: the other stays when one is switched off", side.Tab == SidePanel.Looking && Seen().Contains("Lookingatyou"));
        c.ZoneTab = true;
        side.Show("");
        Ok("two side tabs: closed again", side.Tab == "" && Too() == "");
        plugin.Neighbours.Read = read;
        plugin.Watchers.Read = look;
        plugin.Watchers.Clear();
        (c.Locked, c.Watchers, c.SideHeight) = (locked, watch, 0);
        c.SideSizes.Clear();
        Settle(0.6);
    }
}
