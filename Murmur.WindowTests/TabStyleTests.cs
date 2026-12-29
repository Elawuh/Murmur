using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestTabStyles()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        plugin.Store.Clear();
        plugin.Store.Closed.Clear();
        c.Popouts.Clear();
        plugin.SyncPopouts();
        w.Open(Convs.Home);
        c.TellWindow = true;
        string[] names =
        [
            "Juno Farrow",
            "Sela Marsh",
            "Hale Winter",
            "Miri Ashdown",
            "Corin Bly",
            "Wren Halloway",
            "Hazel Frost",
            "Nell Ashby",
            "Tam Reed",
            "Odile Pemberton",
            "Rook Tanner",
            "Ivy Lockhart",
        ];
        void Tells(int from, int to)
        {
            for (var i = from; i < to; i++)
                Say(XivChatType.TellIncoming, names[i], "hello from " + names[i].Split(' ')[0]);
            Frames(4);
        }

        Tells(0, 7);
        var dock = c.Docks.Find(d => d.Tells)!;
        var pop = "Murmur###MurmurPop" + dock.Id;
        void Put(float width, float height)
        {
            ImGui.SetWindowPos(pop, new Vector2(470, 120));
            ImGui.SetWindowSize(pop, new Vector2(width, height));
            Frames(4);
        }

        string Of(int i) => Convs.Tell(names[i], plugin.HomeWorld);
        var spots = (Dictionary<string, (Vector2 From, Vector2 To)>)typeof(Panels).GetField("spots", Any)!.GetValue(plugin.Panels)!;
        Vector2 Mid(string conv) => (spots[conv].From + spots[conv].To) / 2;
        void Drag(Vector2 from, Vector2 to)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 10; i++)
            {
                var p = Vector2.Lerp(from, to, i / 10f);
                io.AddMousePosEvent(p.X, p.Y);
                Frames(1);
            }

            Frames(3);
            io.AddMouseButtonEvent(0, false);
            Frames(4);
        }

        string Order() => string.Join(" ", dock.Root.Tabs.Select(t => Names.Of(t).Split(' ')[0]));
        Put(380, 320);
        Ok("tab styles: one row to begin with", c.TellTabs == TabStyle.Row && dock.Root.Style == TabStyle.Row);
        Shot("99a-row");

        foreach (var style in new[] { TabStyle.Stacked, TabStyle.Side, TabStyle.Icons })
        {
            var name = style.ToString().ToLowerInvariant();
            c.TellTabs = style;
            Put(380, 320);
            var seen = Paint.Letters();
            Shot("99-" + name);
            var beside = style != TabStyle.Stacked;
            if (style == TabStyle.Icons)
            {
                Ok("tab styles: icons is a slim strip", dock.Root.Style == style && dock.Root.List is > 30 and < 40, dock.Root.List);
                Ok("tab styles: with the name on hover", Hover("JunoFarrow", Mid(Of(0)), Mid(Of(0)) + new Vector2(1, 0)) is not null);
            }
            else
                Ok(
                    $"tab styles: {name} shows every full name",
                    dock.Root.Style == style && names.Take(7).All(n => seen.Contains(n.Replace(" ", ""))),
                    seen
                );
            var tabs = dock.Root.Tabs;
            Ok(
                $"tab styles: {name} has no two on top of each other",
                tabs.All(a =>
                    tabs.All(b =>
                        a == b
                        || spots[a].To.X <= spots[b].From.X
                        || spots[b].To.X <= spots[a].From.X
                        || spots[a].To.Y <= spots[b].From.Y
                        || spots[b].To.Y <= spots[a].From.Y
                    )
                )
            );
            Say(XivChatType.TellIncoming, names[1], "read me");
            Frames(3);
            var at = Mid(Of(4));
            ClickOn(at.X, at.Y);
            Frames(4);
            Ok($"tab styles: {name} opens the one you click", dock.Root.Open == Of(4) && Paint.Letters().Contains("hellofromCorin"));
            var before = Order();
            Drag(Mid(Of(6)), spots[Of(1)].From + new Vector2(6, 4));
            Ok(
                $"tab styles: {name} can be put in another order",
                dock.Root.Tabs.IndexOf(Of(6)) < dock.Root.Tabs.IndexOf(Of(1)) && dock.Root.Tabs.Count == 7,
                before + " > " + Order()
            );
            var last = dock.Root.Tabs[^1];
            Drag(Mid(Of(6)), spots[last].To - new Vector2(4, 3));
            Ok($"tab styles: {name} and to the end again", dock.Root.Tabs[^1] == Of(6) && dock.Root.Tabs.Count == 7, Order());

            Tells(7, names.Length);
            Put(380, 200);
            Ok($"tab styles: {name} leaves room for the chat", dock.Root.Head <= 200 * 0.5f, dock.Root.Head);
            Shot($"99-{name}-many");
            for (var i = 0; i < 6; i++)
            {
                var row = dock.Root.At + new Vector2(beside ? 18 : 30, beside ? 90 : 45);
                ImGui.GetIO().AddMousePosEvent(row.X, row.Y);
                ImGui.GetIO().AddMouseWheelEvent(0, -2);
                Frames(2);
            }

            Frames(3);
            Ok($"tab styles: {name} scrolls when there are too many", dock.Root.Scroll > 0, dock.Root.Scroll);
            dock.Root.Open = Of(0);
            Frames(4);
            var first = Mid(Of(0));
            Ok(
                $"tab styles: {name} brings the open one into sight",
                first.Y > dock.Root.At.Y && first.Y < dock.Root.At.Y + (beside ? dock.Root.Size.Y : dock.Root.Head),
                first
            );
            Say(XivChatType.TellIncoming, names[11], "over here");
            Frames(4);
            if (beside)
            {
                var arrow = Hover(
                    "Goto",
                    dock.Root.At + new Vector2(dock.Root.List / 2, 100),
                    dock.Root.At + new Vector2(dock.Root.List / 2, 195)
                );
                Ok("tab styles: an arrow points at what is out of sight", arrow is not null);
                if (arrow is { } a)
                    ClickOn(a.X, a.Y + 2);
                Frames(4);
                Ok(
                    "tab styles: and goes there",
                    dock.Root.Tabs.IndexOf(dock.Root.Open) >= (style == TabStyle.Icons ? 5 : 6),
                    dock.Root.Open
                );
            }

            Put(200, 100);
            Ok($"tab styles: {name} is one row where there's no room", dock.Root.Style == TabStyle.Row);
            Put(380, 320);
            foreach (var n in names.Skip(7))
                w.ClosePop(Convs.Tell(n, plugin.HomeWorld));
            Frames(4);
        }

        Put(380, 320);
        var out2 = Mid(Of(2));
        Drag(out2, new Vector2(300, 60));
        Ok("tab styles: one can still be dragged out", dock.Find(Of(2)) is null, Order());
        c.TellTabs = TabStyle.Row;
        c.TellWindow = false;
        c.Popouts.Clear();
        plugin.SyncPopouts();
        plugin.Store.Clear();
        plugin.Store.Closed.Clear();
        Frames(3);
    }

    // The same table whichever channel it was sent to.
    private void TestTablesAnywhere()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        var was = c.Layout;
        string[] table =
        [
            "　D3　　　D4　　|a　　　MT  D4",
            "　　　MT　　　　  |b　　D3　　　H2",
            "　　D1　D2　　　|c　　H1　　　D2",
            "　　　 ST　　　　  |d　　　D1   ST",
            "　H1　　　H2　　|e",
        ];
        foreach (var layout in new[] { Murmur.Layout.Blocks, Murmur.Layout.Rows })
        foreach (
            var type in new[]
            {
                XivChatType.Party,
                XivChatType.Alliance,
                XivChatType.Ls1,
                XivChatType.CrossLinkShell1,
                XivChatType.FreeCompany,
                XivChatType.Say,
            }
        )
        {
            c.Layout = layout;
            plugin.Save();
            plugin.Store.Clear();
            w.Open(Convs.Home);
            var conv = Convs.For(type);
            w.Open(conv);
            foreach (var l in table)
                Say(type, "Juno Farrow", l);
            Frames(4);
            var bars = "abcde".Select(x => LineOf("|" + x).X).ToList();
            Ok($"macro: {type} lines up in {layout}", bars.Min() > 10 && bars.Max() - bars.Min() <= Draw.Px(1.5f), string.Join(" ", bars));
            if (type is XivChatType.Party)
                Shot("95-party-" + layout);
        }

        c.Layout = was;
        plugin.Save();
        plugin.Store.Clear();
        w.Open(Convs.Home);
        Frames(3);
    }
}
