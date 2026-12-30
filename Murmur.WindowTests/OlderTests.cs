using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Lumina.Text.ReadOnly;
using Murmur.Core;
using Murmur.Store;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void NotSent(uint id, string text)
    {
        var m = Fake.Of<ILogMessage>(
            ("get_LogMessageId", _ => id),
            ("FormatLogMessageForDebugging", _ => new ReadOnlySeString(Encoding.UTF8.GetBytes(text)))
        );
        foreach (var d in onLog.ToList())
            d.DynamicInvoke(m);
        Frames(4);
    }

    private void TestTooFast()
    {
        const string Wait = "Your message was not heard. You must wait before using /tell, /say, /yell, or /shout again.";
        var (w, c) = (plugin.Window, plugin.Config);
        void SendLine(string s)
        {
            Type(s);
            plugin.Box.Send();
            Frames(3);
        }
        void Heard(string s) => Say(XivChatType.Say, plugin.PlayerName, s);
        void Fresh()
        {
            Clear();
            plugin.Store.Clear();
            plugin.Unsent.Clear();
            w.Open(Convs.Near);
            w.Input.SetTarget(new Target(Chan.Say));
            w.Focus(null, "");
            Frames(3);
        }

        (plugin.Unsent.Least, c.HeldPause) = (0.4f, 0);
        // What an earlier check left above the text box goes away by itself.
        for (var until = DateTime.Now.AddSeconds(6); DateTime.Now < until && Paint.Letters().Contains("stillrunning"); )
            Frames(1);
        Fresh();
        SendLine("one");
        Heard("one");
        SendLine("two");
        NotSent(749, Wait);
        Ok("too fast: it waits, and says so", Text() == "" && Paint.Letters().Contains("1waiting"), Text());
        Shot("90b-too-fast");
        var gone = new List<string>();
        var before = plugin.Outbox.Submit;
        plugin.Outbox.Submit = b => gone.Add(System.Text.Encoding.UTF8.GetString(b));
        void Wait4(int n, double seconds)
        {
            for (var until = DateTime.Now.AddSeconds(seconds); DateTime.Now < until && gone.Count < n; )
                Frames(1);
            Frames(3);
        }
        SendLine("three");
        SendLine("four");
        Type("five, still");
        Ok("too fast: later ones queue up behind it", gone.Count == 0 && Paint.Letters().Contains("3waiting"), string.Join(" | ", gone));
        Wait4(1, 4);
        Heard("two");
        Ok("too fast: they go one at a time", gone is ["/say two"], string.Join(" | ", gone));
        Wait4(3, 5);
        Ok("too fast: in the order they were entered", gone is ["/say two", "/say three", "/say four"], string.Join(" | ", gone));
        Ok("too fast: without touching what you write", Text() == "five, still", Text());
        Ok("too fast: nor any reports", !plugin.Store.Get(Convs.Near).Any(m => m.Text == Wait));

        // The third was on its way before the game refused the second.
        Fresh();
        gone.Clear();
        SendLine("one");
        SendLine("two");
        SendLine("three");
        Heard("one");
        NotSent(749, Wait);
        SendLine("four");
        NotSent(749, Wait);
        gone.Clear();
        Wait4(3, 8);
        Ok("too fast: also when the refusal comes late", gone is ["/say two", "/say three", "/say four"], string.Join(" | ", gone));

        Fresh();
        gone.Clear();
        SendLine("one");
        Heard("one");
        SendLine("two");
        NotSent(749, Wait);
        SendLine("three");
        w.Input.SetTarget(new Target(Chan.Party));
        SendLine("to others");
        Ok("too fast: other channels don't wait", gone.Contains("/party to others"), string.Join(" | ", gone));
        w.Input.SetTarget(new Target(Chan.Say));
        Type("four");
        var line = LineOf("2waiting");
        ClickOn(line.X + 20, line.Y + 6);
        gone.Clear();
        Wait4(1, 2.5);
        Ok("too fast: a click takes them back", Text() == "two¶ three¶ four" && gone.Count == 0, Text());

        Fresh();
        gone.Clear();
        plugin.Outbox.Submit = b =>
        {
            gone.Add("");
            NotSent(749, Wait);
        };
        SendLine("never");
        Wait4(3, 8);
        Ok("too fast: it is tried again when the game says so at once", gone.Count == 3 && Text() == "");
        plugin.Outbox.Submit = b => gone.Add(System.Text.Encoding.UTF8.GetString(b));

        Fresh();
        gone.Clear();
        SendLine("two");
        for (var i = 0; i < 5; i++)
        {
            NotSent(749, Wait);
            if (i < 4)
                Wait4(i + 2, 7);
        }

        Ok(
            "too fast: after a few times it is up to you",
            gone.Count == 5 && plugin.Store.Get(Convs.Near)[^1].Unsent?.Text == "two",
            gone.Count
        );

        Fresh();
        c.TakeBack = false;
        SendLine("two");
        NotSent(749, Wait);
        Ok("too fast: can be off", Text() == "" && plugin.Store.Get(Convs.Near)[^1].Unsent?.Text == "two", Text());
        c.TakeBack = true;
        (plugin.Unsent.Least, c.HeldPause) = (1, 1);
        plugin.Outbox.Submit = before;
        Fresh();
    }

    private void TestUnsent()
    {
        const string Hale = "Hale Winter";
        var (w, here) = (plugin.Window, plugin.HomeWorld);
        var tell = Convs.Tell(Hale, here);
        var why = $"Message to {Hale} could not be sent.";
        var io = ImGui.GetIO();
        void SendLine(string s)
        {
            Type(s);
            plugin.Box.Send();
            Frames(3);
        }
        Vector2 Button()
        {
            var y = LineOf("couldnotbesent").Y + 8;
            for (var x = 90f; x < 860; x += 5)
            {
                io.AddMousePosEvent(x, y);
                Frames(2);
                if (Paint.Letters().Contains("Putitback"))
                    return new Vector2(x + 4, y);
            }
            return default;
        }

        plugin.Store.Clear();
        w.Open(tell);
        w.Input.SetTarget(new Target(Chan.Tell, 0, Hale, here));
        w.Focus(null, "");
        Frames(3);
        SendLine("see you at eight");
        NotSent(50, why);
        Ok(
            "not sent: said in the conversation",
            plugin.Store.Get(tell) is [{ Type: XivChatType.ErrorMessage } m] && m.Text == why,
            plugin.Store.Get(tell).Count
        );
        Ok("not sent: no unread mark for it", plugin.Store.Unread(tell) == 0);
        Type("and bring food");
        var at = Button();
        Shot("90-not-sent");
        Ok("not sent: a button to put it back", at != default);
        ClickOn(at.X, at.Y);
        Frames(3);
        Ok("not sent: in front of what was typed since", Text() == "see you at eight and bring food", Text());
        Ok("not sent: only once", Button() == default);
        Clear();

        SendLine("first");
        Say(XivChatType.TellOutgoing, Hale, "first");
        SendLine("second");
        NotSent(50, why);
        Ok("not sent: the one that didn't arrive", plugin.Store.Get(tell)[^1].Unsent?.Text == "second", plugin.Store.Get(tell)[^1].Unsent);
        var n = plugin.Store.Get(tell).Count;
        NotSent(4711, "Something else entirely.");
        Ok("not sent: other lines are left alone", plugin.Store.Get(tell).Count == n);
        Clear();

        plugin.Config.AskFirst = false;
        w.Open(Convs.Company);
        w.Input.SetTarget(new Target(Chan.FreeCompany));
        SendLine("hello all");
        NotSent(50, why);
        Ok("not sent: a tell's report isn't pinned on another channel", plugin.Store.Get(Convs.Company).Count == 0);
        NotSent(3876, "Unable to send message. Chat is muted.");
        Ok("not sent: works for other channels", plugin.Store.Get(Convs.Company) is [{ Unsent.Text: "hello all" }]);
        plugin.Config.AskFirst = true;
        TestTooFast();
        plugin.Store.Clear();
        w.Open(Convs.Home);
        Clear();
        Frames(3);
    }

    private void TestOlder()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Button = "Showearliermessages";
        var (w, here, today) = (plugin.Window, plugin.HomeWorld, DateTime.Today);
        var stream = (StreamView)typeof(ChatWindow).GetField("stream", Any)!.GetValue(w)!;
        var tell = Convs.Tell(Hale, here);
        var who = plugin.Character;
        void Saved(DateTime time, string conv, string name, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            plugin.History.Add(
                who,
                new ChatMessage
                {
                    Time = time,
                    Type =
                        conv == Convs.Company ? XivChatType.FreeCompany
                        : Convs.IsTell(conv) ? XivChatType.TellIncoming
                        : XivChatType.Say,
                    Conv = conv,
                    Name = name,
                    World = here,
                    Body = bytes,
                    Text = text,
                }
            );
        }
        void Until(Func<bool> done)
        {
            for (var i = 0; i < 300 && !done(); i++)
            {
                Frames(1);
                Thread.Sleep(5);
            }
            Frames(3);
        }
        void Again()
        {
            typeof(Murmur.Plugin).GetProperty("Character")!.SetValue(plugin, "");
            typeof(Murmur.Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
            Frames(3);
        }

        ImGui.GetIO().AddMousePosEvent(890, 20);
        plugin.History.DeleteAll();
        plugin.Store.Clear();
        w.Open(Convs.Home);
        for (var i = 0; i < 3; i++)
            Saved(today.AddDays(-20).AddHours(20).AddMinutes(i), tell, Hale, "three weeks ago " + i);
        Saved(today.AddDays(-3).AddHours(9), Convs.Company, Hale, "company");
        for (var i = 0; i < 700; i++)
            Saved(today.AddDays(-3).AddHours(10).AddSeconds(i / 2), Convs.Near, Juno, "say " + i);
        for (var i = 700; i < 760; i++)
            Saved(today.AddDays(-1).AddHours(10).AddSeconds(i), Convs.Near, Juno, "say " + i);
        Thread.Sleep(700);
        var lines = plugin.Config.LoadLines;
        plugin.Config.LoadLines = 100;
        Again();
        Ok("older: only what was asked for is loaded", plugin.Store.Get(Convs.Near).Count == 100, plugin.Store.Get(Convs.Near).Count);

        Say(XivChatType.TellIncoming, Hale, "back again");
        w.Open(tell);
        Until(() => plugin.Older.With(tell).Count > 1);
        Ok(
            "older: a tell from weeks ago comes back by itself",
            plugin.Older.With(tell) is [{ Text: "three weeks ago 0" }, _, _, { Text: "back again" }],
            plugin.Older.With(tell).Count
        );
        var text = Paint.Letters();
        Ok(
            "older: with the day it was",
            text.Contains(Murmur.Store.Period.LongDay(today.AddDays(-20), today).Replace(" ", "")) && text.Contains("Today")
        );
        Ok("older: nothing more to ask for", !text.Contains(Button));
        Shot("91-older-tell");

        w.Open(Convs.Near);
        Frames(4);
        Shot("92-older-end");
        void Press()
        {
            ImGui.GetIO().AddMousePosEvent(w.At.X + 200, w.At.Y + 150);
            Frames(2);
            for (var i = 0; i < 200 && !Paint.Letters().Contains(Button); i++)
            {
                ImGui.GetIO().AddMouseWheelEvent(0, 30);
                Frames(2);
            }
            var at = LineOf(Button);
            ClickOn(at.X + 5, at.Y + 6);
        }
        Press();
        Until(() => plugin.Older.With(Convs.Near).Count > 100);
        var near = plugin.Older.With(Convs.Near).Select(m => m.Text).ToList();
        Ok(
            "older: the button goes on into the saved chat",
            near.Count == 400 && near.SequenceEqual(Enumerable.Range(360, 400).Select(i => "say " + i)),
            (near.Count, near[0])
        );
        Ok("older: you stay where you were", Paint.Letters().Contains("say660") && !Paint.Letters().Contains("say759"));
        Shot("93-older-more");
        Press();
        Until(() => plugin.Older.With(Convs.Near).Count > 400);
        Press();
        Until(() => plugin.Older.With(Convs.Near).Count > 700);
        near = plugin.Older.With(Convs.Near).Select(m => m.Text).ToList();
        Ok(
            "older: to the very first, none missing or twice",
            near.SequenceEqual(Enumerable.Range(0, 760).Select(i => "say " + i)),
            (near.Count, near[0])
        );
        Ok("older: then it says so", plugin.Older.Done(Convs.Near) && Paint.Letters().Contains("everythingMurmurhassaved"));
        Say(XivChatType.Say, Juno, "and a new one");
        Frames(2);
        Ok(
            "older: new messages still arrive",
            plugin.Older.With(Convs.Near).Count == 761 && plugin.Older.With(Convs.Near)[^1].Text == "and a new one"
        );

        w.Open(Convs.Home);
        Frames(3);
        plugin.Older.Ask(Convs.Home);
        Until(() => plugin.Older.With(Convs.Home).Count > 102);
        plugin.Older.Ask(Convs.Home);
        Until(() => plugin.Older.With(Convs.Home).Count > 402);
        plugin.Older.Ask(Convs.Home);
        Until(() => plugin.Older.Done(Convs.Home));
        near = plugin.Older.With(Convs.Home).Select(m => m.Text).ToList();
        Ok(
            "older: Home in one piece, in the right order",
            near.Count == 762 && near[0] == "company" && near[1] == "say 0" && near.Distinct().Count() == 762,
            (
                near.Count,
                near[0],
                near[1],
                string.Join(", ", near.GroupBy(t => t).Where(g => g.Count() > 1).Take(5).Select(g => g.Key)),
                near.Where(t => !t.StartsWith("say")).Aggregate("", (a, b) => a + "/" + b)
            )
        );

        List<ChatMessage> Results(ChatSearch s) => (List<ChatMessage>)typeof(ChatSearch).GetField("found", Any)!.GetValue(s)!;
        bool Looking() => stream.Above.StartsWith("Looking");
        w.Open(Convs.Party);
        Frames(3);
        w.Search.Start("weeks AGO");
        Frames(2);
        Ok(
            "search: what is loaded first",
            Results(w.Search).Count == 0 && Looking() && Paint.Letters().Contains("Lookingthroughyoursavedchat")
        );
        Until(() => !Looking());
        Ok(
            "search: finds what was saved weeks ago",
            Results(w.Search).Select(m => m.Text).SequenceEqual(["three weeks ago 0", "three weeks ago 1", "three weeks ago 2"])
                && Paint.Letters().Contains("threeweeksago2"),
            Results(w.Search).Count
        );
        Shot("94-search-saved");
        // The box keeps its own text while it has the keyboard.
        w.Search.Close();
        Frames(2);
        w.Search.Start("nobody ever said this");
        Frames(2);
        Until(() => !Looking());
        Ok("search: says so when there is nothing", Paint.Letters().Contains("Nomessagesmatch"));

        w.Search.Close();
        Frames(2);
        w.Search.Start("say");
        Frames(2);
        var had = Results(w.Search).Count;
        Ok("search: starts with the loaded ones", had is > 99 and < 760 && Looking(), had);
        ImGui.GetIO().AddMousePosEvent(w.At.X + 200, w.At.Y + 150);
        Frames(2);
        ImGui.GetIO().AddMouseWheelEvent(0, 8);
        Frames(3);
        // Three digits, so that none is the start of another.
        var inView = System.Text.RegularExpressions.Regex.Matches(Paint.Letters(), "say[1-7][0-9]{2}").Select(m => m.Value).ToList();
        var line = inView[inView.Count / 2];
        var y = LineOf(line).Y;
        Until(() => !Looking());
        Ok(
            "search: all of them, none missing or twice",
            Results(w.Search).Count(m => m.Text.StartsWith("say ")) == 760
                && Results(w.Search).Distinct().Count() == Results(w.Search).Count,
            (had, Results(w.Search).Count)
        );
        Ok(
            "search: you stay where you were when older ones come",
            inView.Count > 2 && y > 5 && Math.Abs(LineOf(line).Y - y) < 2,
            (line, inView.Count, y, LineOf(line).Y)
        );
        Shot("95-search-grown");

        w.TogglePop(Convs.Company);
        Frames(4);
        var panel = plugin.Panels.All[Convs.Company];
        panel.Search.Start("a");
        Until(() => Results(panel.Search).Count > 0);
        Thread.Sleep(400);
        Frames(5);
        Ok("search: a popout only finds its own", Results(panel.Search) is [{ Text: "company" }], Results(panel.Search).Count);
        panel.Search.Close();
        w.TogglePop(Convs.Company);
        Frames(4);

        plugin.Config.SaveHistory = false;
        w.Search.Start("weeks ago");
        Frames(3);
        Ok("search: only what is loaded when chat isn't saved", !Looking() && Results(w.Search).Count is 0 or 3, Results(w.Search).Count);
        w.Search.Close();
        w.Open(Convs.Home);
        Frames(3);
        Ok("search: nothing is left of it afterwards", stream.Above == "" && !Paint.Letters().Contains("Looking"));
        Ok("older: nothing is offered when chat isn't saved", !plugin.Older.Can(Convs.Company));
        plugin.Config.SaveHistory = true;
        plugin.Config.LoadLines = lines;
        plugin.History.DeleteAll();
        plugin.Store.Clear();
        stream.ScrollToEnd();
        Again();
        w.Open(Convs.Home);
        Ok("older: nor when there is nothing", !plugin.Older.Can(Convs.Home));
        Frames(3);
    }
}
