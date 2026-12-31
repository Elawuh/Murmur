using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // The time as a part of the message, which is selected and copied like the rest of it.
    private void TestTimeInFront()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Me = "Wren Halloway";
        var (w, c, io) = (plugin.Window, plugin.Config, ImGui.GetIO());
        var keys = false;
        var real = StreamView.CopyKeys;
        StreamView.CopyKeys = () => keys;
        var (layout, lineUp, clock) = (c.Layout, c.LineUp, c.Clock24);
        plugin.Store.Clear();
        w.Open(Convs.Home);
        SetSize(new Vector2(20, 60), new Vector2(440, 440));
        Say(XivChatType.Say, Hale, "the cat took it");
        Say(XivChatType.Say, Hale, "again");
        Say(XivChatType.FreeCompany, Juno, "maps tomorrow");
        Say(XivChatType.FreeCompany, Juno, "maps tomorrow");
        Say(XivChatType.FreeCompany, Me, "bringing snacks");
        Say(XivChatType.Say, Juno, "שלום לכולם");

        // Everything from the first message on, as it is copied.
        string All()
        {
            Frames(4);
            var from = Paint.Find("[") ?? Paint.Find("HaleWinter") ?? new Vector2(5, 5);
            io.AddMousePosEvent(from.X + 1, from.Y + 10);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(1);
            io.AddMousePosEvent(from.X + 60, from.Y + 60);
            Frames(1);
            io.AddMousePosEvent(440, 440);
            Frames(2);
            io.AddMouseButtonEvent(0, false);
            Frames(2);
            copied.Clear();
            keys = true;
            Frames(3);
            keys = false;
            Frames(1);
            var got = copied.Count == 1 ? copied[0] : $"{copied.Count} copies";
            return Regex.Replace(got, @"\[\d{1,2}:\d\d\] ", "[T] ").Replace("\n", " | ");
        }

        void Is(string what, string wanted) => Ok("time in front: " + what, All() is var got && got == wanted, got);
        void Style(Layout l, bool up, bool front)
        {
            (c.Layout, c.LineUp, c.TimeInFront) = (l, up, front);
            plugin.Save();
            plugin.Restyle();
            Frames(6);
        }

        Style(Layout.Blocks, false, false);
        Ok("time in front: off, it isn't in the text", !All().Contains("[T]"), All());
        Style(Layout.Blocks, false, true);
        Is(
            "in blocks",
            $"[T] {Hale}: the cat took it | [T] again | [T] FC {Juno}: maps tomorrow ×2 | [T] FC bringing snacks | [T] {Juno}: שלום לכולם"
        );
        io.AddMousePosEvent(620, 40);
        Frames(3);
        Shot("111-time-in-front");
        // Behind the tag, wherever that is.
        var (tag, text) = (Paint.Find("FCJunoFarrow"), Paint.Find("[", true));
        Ok("time in front: the channel comes after it", tag is { } t && text is { } x && t.X > x.X, $"{tag} {text}");
        Style(Layout.Rows, false, true);
        Is(
            "in rows",
            $"[T] {Hale}: the cat took it | [T] {Hale}: again | [T] FC {Juno}: maps tomorrow ×2 | [T] FC {Me}: bringing snacks | [T] {Juno}: שלום לכולם"
        );
        Shot("111-time-in-front-rows");
        Style(Layout.Blocks, true, true);
        Is(
            "with lined up text, once for the same minute",
            $"[T] {Hale}: the cat took it | again | [T] FC {Juno}: maps tomorrow ×2 | [T] FC bringing snacks | [T] {Juno}: שלום לכולם"
        );
        Shot("111-time-in-front-lined-up");
        c.Clock24 = !clock;
        Style(Layout.Blocks, false, true);
        var now = DateTime.Now;
        Ok(
            "time in front: follows the clock setting",
            Paint.Letters().Contains(now.ToString(c.Clock24 ? "[HH:mm]" : "[h:mm]"))
                || Paint.Letters().Contains(now.AddMinutes(-1).ToString(c.Clock24 ? "[HH:mm]" : "[h:mm]")),
            Paint.Letters()
        );
        c.Clock24 = clock;

        // A macro with columns stays in line, and what is pinned too.
        plugin.Store.Clear();
        foreach (var line in new[] { "Towers　　North　　South", "First　　　MT　H1　　OT　H2" })
            Say(XivChatType.Party, Hale, line);
        Style(Layout.Blocks, false, true);
        Shot("111-time-in-front-table");
        var (one, two) = (Paint.Find("Towers"), Paint.Find("First"));
        Ok("time in front: columns stay in line", one is { } n && two is { } m && Math.Abs(n.X - m.X) < 2, $"{one} {two}");

        plugin.Store.Clear();
        StreamView.CopyKeys = real;
        (c.Layout, c.LineUp, c.TimeInFront) = (layout, lineUp, false);
        plugin.Save();
        plugin.Restyle();
        SetSize(new Vector2(20, 220), new Vector2(400, 285));
        Frames(4);
    }
}
