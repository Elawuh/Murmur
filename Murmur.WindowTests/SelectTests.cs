using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestSelecting()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow";
        var (w, c, io) = (plugin.Window, plugin.Config, ImGui.GetIO());
        var keys = false;
        var real = StreamView.CopyKeys;
        StreamView.CopyKeys = () => keys;
        var layout = c.Layout;
        plugin.Store.Clear();
        w.Open(Convs.Home);
        SetSize(new Vector2(20, 60), new Vector2(420, 440));
        Say(XivChatType.Say, Hale, "taken by a cat, so yes");
        Say(
            XivChatType.Say,
            Juno,
            "wait :pizza: it bit me yesterday, and then it went on to sleep on every single warm blanket in the house"
        );
        Say(XivChatType.FreeCompany, Hale, "maps tomorrow");
        Frames(6);

        // Just before the first letter of one word, to just behind the last letter of another.
        void Drag(string a, string b, bool show = false)
        {
            var from = Paint.Find(a) ?? new Vector2(5, 5);
            var to = Paint.Find(b, true) ?? new Vector2(5, 5);
            to.X += 5;
            io.AddMousePosEvent(from.X + 1, from.Y + 10);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(1);
            io.AddMousePosEvent((from.X + to.X) / 2, (from.Y + to.Y + 20) / 2);
            Frames(1);
            io.AddMousePosEvent(to.X + 1, to.Y + 10);
            Frames(2);
            if (show)
                Shot("98-select");
            io.AddMouseButtonEvent(0, false);
            Frames(2);
        }

        string Copied()
        {
            copied.Clear();
            keys = true;
            Frames(3);
            keys = false;
            Frames(1);
            return copied.Count == 1 ? copied[0] : $"{copied.Count} copies";
        }

        void Is(string what, string wanted) => Ok("select: " + what, Copied() is var got && got == wanted, got.Replace("\n", " | "));

        foreach (var style in new[] { Layout.Blocks, Layout.Rows })
        {
            c.Layout = style;
            plugin.Save();
            plugin.Restyle();
            Frames(6);
            Drag("cat", "yes");
            Is($"part of a message, {style}", "cat, so yes");
            Drag("Hale", "yes");
            Is($"with the name, {style}", $"{Hale}: taken by a cat, so yes");
            Drag("wait", "yesterday");
            Is($"with an emoji in it, {style}", "wait :pizza: it bit me yesterday");
            Drag("yesterday", "blanket");
            Is($"over a line break, {style}", "yesterday, and then it went on to sleep on every single warm blanket");
            Drag("cat", "maps", style == Layout.Blocks);
            Is(
                $"several messages, {style}",
                $"cat, so yes\n{Juno}: wait :pizza: it bit me yesterday, and then it went on to sleep on every single warm blanket in the house\n"
                    + $"FC {Hale}: maps"
            );
            Drag("maps", "cat");
            Ok($"select: upwards too, {style}", Copied().StartsWith(", so yes\n") && copied[0].EndsWith($"FC {Hale}"), copied[0]);
        }

        c.Layout = Layout.Blocks;
        c.PeopleLooks[$"{Hale}@{plugin.HomeWorld}"] = new NameLook { Gradient = true, Glow = true };
        plugin.Save();
        plugin.Restyle();
        Frames(6);
        Drag("cat", "yes");
        Is("after a glowing name", "cat, so yes");
        Drag("Winter", "taken");
        Is("from the middle of a glowing name", "Winter: taken");

        void Press(Vector2 at, int times)
        {
            io.AddMousePosEvent(at.X, at.Y);
            Frames(40);
            for (var i = 0; i < times; i++)
            {
                io.AddMouseButtonEvent(0, true);
                Frames(1);
                io.AddMouseButtonEvent(0, false);
                Frames(1);
            }
        }

        var word = (Paint.Find("tomorrow") ?? default) + new Vector2(12, 10);
        Press(word, 2);
        Is("a double click takes the word", "tomorrow");
        Press(word, 3);
        Is("a third takes all of it", $"FC {Hale}: maps tomorrow");
        io.AddMouseButtonEvent(1, true);
        Frames(1);
        io.AddMouseButtonEvent(1, false);
        Frames(4);
        Shot("98b-select-menu");
        copied.Clear();
        var option = Paint.Find("Copyselected") ?? default;
        ClickOn(option.X + 6, option.Y + 8);
        Ok("select: also from the menu", copied is [var one] && one == $"FC {Hale}: maps tomorrow", string.Join(" | ", copied));
        Frames(30);
        Press(word, 1);
        copied.Clear();
        keys = true;
        Frames(2);
        keys = false;
        Frames(1);
        Ok("select: a click takes nothing", copied.Count == 0, string.Join(" | ", copied));

        c.LineUp = true;
        plugin.Save();
        plugin.Restyle();
        Frames(6);
        Drag("cat", "maps");
        Ok(
            "select: with the text lined up",
            Copied().StartsWith($"cat, so yes\n{Juno}: wait") && copied[0].EndsWith($"\nFC {Hale}: maps"),
            copied[0]
        );
        c.LineUp = false;
        plugin.HideNames(true);
        Frames(4);
        Drag("cat", "yes");
        Is("with names hidden", "cat, so yes");
        Drag("FC", "maps");
        Ok("select: hidden names stay hidden", !Copied().Contains("Hale") && copied[0].Contains("maps"), copied[0]);
        plugin.HideNames(false);
        Frames(4);

        // While the mouse is still down.
        void Held(string a, string b, Action then)
        {
            var (from, to) = (Paint.Find(a) ?? new Vector2(5, 5), Paint.Find(b, true) ?? new Vector2(5, 5));
            io.AddMousePosEvent(from.X + 1, from.Y + 10);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(1);
            io.AddMousePosEvent(to.X + 5, to.Y + 10);
            Frames(2);
            then();
            io.AddMouseButtonEvent(0, false);
            Frames(2);
        }

        void Comes(string text)
        {
            Say(XivChatType.Say, Juno, text);
            Frames(3);
        }

        Held("cat", "yes", () => Comes("hello there"));
        Is("a new message while dragging", "cat, so yes");
        Comes("and more");
        Is("a new message after it", "cat, so yes");
        Comes("and more");
        Is("the same one twice", "cat, so yes");
        Held("cat", "yes", () =>
        {
            plugin.Restyle();
            Comes("with everything made anew");
        });
        Is("also when all lines are made anew", "cat, so yes");
        plugin.Restyle();
        Frames(3);
        Is("and once more after it", "cat, so yes");
        var friends = plugin.People.ReadFriends;
        plugin.People.ReadFriends = () => [(Hale, plugin.HomeWorld)];
        plugin.People.Refresh();
        plugin.Restyle();
        Frames(3);
        Is("the name got a mark", "cat, so yes");
        plugin.People.ReadFriends = friends;
        plugin.People.Refresh();
        plugin.Restyle();
        Frames(3);

        for (var i = 0; i < 30; i++)
            Say(XivChatType.Say, i % 2 == 0 ? Hale : Juno, $"number {i} of many");
        Frames(8);
        string There() => Paint.Letters();
        bool Count(int n) => There().Contains($"{n}new");
        var place = Paint.Find("number27") ?? default;
        Held("number27", "27of", () =>
        {
            Ok("select: nothing new, no button", !There().Contains("0new") && !Count(1));
            for (var i = 0; i < 4; i++)
                Comes($"busy {i}");
            Ok("select: the text stays under the mouse", Paint.Find("number27") == place, (Paint.Find("number27"), place));
            Ok("select: how many came in", Count(4), There());
        });
        Comes("busy 4");
        Ok("select: it also waits for the copying", Paint.Find("number27") == place && Count(5), There());
        Shot("98c-select-new");
        Is("in a busy chat", "number 27 of");
        Frames(20);
        Ok(
            "select: the chat goes on once it is copied",
            There().Contains("busy4") && !Count(5) && Paint.Find("number27") != place,
            There()
        );

        void Again(string what, Action then)
        {
            Comes("mark " + what[^3..]);
            Frames(20);
            Drag("mark" + what[^3..], "mark" + what[^3..]);
            Comes("late one");
            Comes("later one");
            Ok($"select: held again, {what}", Count(2), There());
            then();
            Frames(6);
            Ok($"select: {what} goes back to the end", There().Contains("laterone") && !There().Contains("2new"), There());
            for (var i = 0; i < 12; i++)
                Comes($"filler {i}");
            Frames(20);
        }

        Again("a click elsewhere", () => ClickOn(W - 3, 3));
        Again("the button", () =>
        {
            var at = Paint.Find("2new") ?? default;
            ClickOn(at.X + 6, at.Y + 8);
        });
        Again("sending something", () =>
        {
            plugin.Window.ShowEnd();
            Frames(2);
        });
        ClickOn(W - 3, 3);
        Frames(6);

        // Scrolling up is a choice, so it stays there afterwards.
        Comes("mark up");
        Frames(20);
        Drag("markup", "markup");
        io.AddMousePosEvent(w.At.X + 200, w.At.Y + 150);
        Frames(2);
        io.AddMouseWheelEvent(0, 5);
        Frames(12);
        Comes("while up there");
        ClickOn(W - 3, 3);
        Frames(6);
        // Text of a long block is there below what can be seen, too.
        var below = Paint.Find("whileupthere") is not { } spot || spot.Y > w.At.Y + 440;
        Ok("select: not after scrolling up", below && Count(1), There());
        w.Open(Convs.Company);
        Frames(3);
        w.Open(Convs.Home);
        for (var i = 0; i < 30; i++)
            Say(XivChatType.Say, i % 2 == 0 ? Hale : Juno, $"number {i} of many");
        Frames(30);
        var low = Paint.Find("number29") ?? default;
        io.AddMousePosEvent(low.X + 2, low.Y + 10);
        Frames(2);
        io.AddMouseButtonEvent(0, true);
        Frames(1);
        io.AddMousePosEvent(low.X, 20);
        for (var i = 0; i < 400 && Paint.Find("number5of") is null; i++)
            Frames(1);
        io.AddMouseButtonEvent(0, false);
        Frames(2);
        var many = Copied();
        Ok("select: goes on above what fits", many.Contains("number 8 of many\n") && many.Contains("number 28 of many\n"), many);
        Ok("select: and stays up there", Paint.Letters().Contains("number5of"), Paint.Letters());

        w.Open(Convs.Company);
        Frames(3);
        copied.Clear();
        keys = true;
        Frames(2);
        Ok("select: gone in another tab", copied.Count == 0);
        StreamView.CopyKeys = real;
        w.Open(Convs.Home);
        Frames(6);
        TestHeldCopy(() => Drag("number27", "27of"));
        c.Layout = layout;
        c.PeopleLooks.Clear();
        plugin.Save();
        plugin.Restyle();
        plugin.Store.Clear();
        w.Open(Convs.Home);
        ClickOn(W - 3, 3);
        Frames(3);
    }
}
