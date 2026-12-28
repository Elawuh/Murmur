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
            text.Contains(LogWindow.DayName(today.AddDays(-20), today).Replace(" ", "")) && text.Contains("Today")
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

        plugin.Config.SaveHistory = false;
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
