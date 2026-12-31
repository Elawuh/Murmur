using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestSideSize()
    {
        var (w, c, side, read) = (plugin.Window, plugin.Config, plugin.Side, plugin.Neighbours.Read);
        var (place, locked) = (w.At, c.Locked);
        plugin.Neighbours.Read = () =>
            Enumerable.Range(1, 40).Select(i => new Murmur.Game.Neighbours.Person("Extra " + (char)('A' + (i % 26)), plugin.HomeWorld, i));
        void Pull(Vector2 from, Vector2 by)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 4; i++)
            {
                io.AddMousePosEvent(from.X + (by.X * i / 4), from.Y + (by.Y * i / 4));
                Frames(1);
            }

            Shot(side.OnLeft ? "99b-side-size-left" : "99-side-size");
            io.AddMouseButtonEvent(0, false);
            Frames(3);
        }

        bool Near(Vector2 size, float x, float y) => Math.Abs(size.X - x) < 2 && Math.Abs(size.Y - y) < 2;
        (c.Locked, c.SideWidth, c.SideHeight) = (false, 200, 0);
        c.SideSizes.Clear();
        w.Open(Convs.Home);
        side.Show(SidePanel.Zone);
        for (var until = DateTime.Now.AddSeconds(1.2); DateTime.Now < until; )
            Frames(1);
        var (at, was) = side.Drawn;
        Ok("side size: as tall as the chat at first", side.Full, was);
        Pull(at + new Vector2(was.X / 2, was.Y - 3), new Vector2(30, -80));
        Ok("side size: shorter from the bottom, no wider", Near(side.Drawn.Size, was.X, was.Y - 80), side.Drawn.Size);
        var now = side.Drawn.Size;
        Pull(at + new Vector2(now.X - 3, now.Y - 30), new Vector2(40, 20));
        Ok("side size: wider from the edge, no taller", Near(side.Drawn.Size, now.X + 40, now.Y), side.Drawn.Size);
        now = side.Drawn.Size;
        Pull(at + new Vector2(now.X - 14, now.Y - 3), new Vector2(-60, -30));
        Ok("side size: both from the corner", Near(side.Drawn.Size, now.X - 60, now.Y - 30), side.Drawn.Size);
        now = side.Drawn.Size;
        side.Show(SidePanel.Looking);
        Frames(3);
        Ok("side size: the others keep their own", Math.Abs(side.Drawn.Size.X - was.X) < 2, side.Drawn.Size);
        side.Show(SidePanel.Zone);
        Frames(3);
        Ok("side size: kept when it's opened again", Near(side.Drawn.Size, now.X, now.Y), side.Drawn.Size);
        Pull(at + new Vector2(now.X - 14, now.Y - 3), new Vector2(-400, -400));
        Ok("side size: not smaller than the tabs", side.Drawn.Size is { X: > 120, Y: > 80 }, side.Drawn.Size);
        Shot("99a-side-size-least");
        var small = side.Drawn.Size;
        Pull(at + new Vector2(small.X / 2, small.Y - 3), new Vector2(0, 500));
        Ok("side size: all the way down is as tall as it needs", side.Full && c.SideSizes[SidePanel.Zone].Tall == 0, side.Drawn.Size);

        plugin.ResetPlaces();
        Frames(3);
        Ok(
            "side size: back to normal with the window positions",
            Math.Abs(side.Drawn.Size.X - (Murmur.UI.Draw.Px(227))) < 2,
            side.Drawn.Size
        );
        ImGui.SetWindowPos("Murmur###MurmurMain", place);
        Frames(3);
        c.Locked = true;
        Frames(2);
        was = side.Drawn.Size;
        Pull(at + new Vector2(was.X / 2, was.Y - 3), new Vector2(0, -80));
        Ok("side size: not while it's locked", side.Drawn.Size == was, side.Drawn.Size);
        c.Locked = false;

        c.SideSizes.Clear();
        ImGui.SetWindowPos("Murmur###MurmurMain", new Vector2(W - w.Width - 5, place.Y));
        Frames(4);
        (at, was) = side.Drawn;
        Pull(at + new Vector2(14, was.Y - 3), new Vector2(50, -60));
        Ok(
            "side size: the other way round on the left",
            side.OnLeft && Near(side.Drawn.Size, was.X - 50, was.Y - 60) && Math.Abs(side.Drawn.At.X - at.X - 50) < 2,
            side.Drawn
        );
        ImGui.SetWindowPos("Murmur###MurmurMain", place);
        side.Show("");
        plugin.Neighbours.Read = read;
        (c.Locked, c.SideWidth, c.SideHeight) = (locked, 200, 0);
        c.SideSizes.Clear();
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(3);
    }
}
