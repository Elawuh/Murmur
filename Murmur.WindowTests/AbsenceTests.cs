using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestTabbedOut(StreamView stream)
    {
        const string Juno = "Juno Farrow";
        const string Hale = "Hale Winter";
        var w = plugin.Window;
        void Leave(bool on)
        {
            plugin.Absence.InFront = () => !on;
            Frames(2);
        }

        w.Open(Convs.Company);
        Say(XivChatType.FreeCompany, Juno, "seen as it came");
        Frames(3);
        Ok("tabbed out: no line while you're here", stream.NewFrom is null);
        Leave(true);
        Say(XivChatType.FreeCompany, Juno, "missed this");
        Say(XivChatType.FreeCompany, Hale, "and this");
        Leave(false);
        Frames(2);
        Ok("tabbed out: the line is above the first one missed", stream.NewFrom?.Text == "missed this", stream.NewFrom?.Text);
        Ok("tabbed out: and shows", Paint.Letters().Contains("New"));
        Shot("37-tabbed-out");
        Say(XivChatType.FreeCompany, Hale, "now you're back");
        Frames(2);
        Ok("tabbed out: it stays there once you're back", stream.NewFrom?.Text == "missed this", stream.NewFrom?.Text);
        Leave(true);
        Leave(false);
        Ok("tabbed out: leaving without missing anything keeps it", stream.NewFrom?.Text == "missed this", stream.NewFrom?.Text);
        Leave(true);
        Say(XivChatType.FreeCompany, Juno, "missed later");
        Leave(false);
        Ok("tabbed out: the next time moves it", stream.NewFrom?.Text == "missed later", stream.NewFrom?.Text);
        Say(XivChatType.FreeCompany, plugin.PlayerName, "caught up");
        Frames(2);
        Ok("tabbed out: answering takes it away", stream.NewFrom is null);

        w.TogglePop(Convs.Party);
        Frames(4);
        var pop = (StreamView)typeof(Panel).GetField("stream", Any)!.GetValue(plugin.Panels.All[Convs.Party])!;
        w.Open(Convs.Company);
        Say(XivChatType.Party, Juno, "in the popout");
        Leave(true);
        Say(XivChatType.Party, Hale, "missed in the popout");
        Leave(false);
        Ok("tabbed out: popouts have their own", pop.NewFrom?.Text == "missed in the popout" && stream.NewFrom is null, pop.NewFrom?.Text);
        Thread.Sleep(520);
        plugin.Config.Docks.First(d => d.Find(Convs.Party) is not null).Small = true;
        Frames(3);
        Thread.Sleep(520);
        Say(XivChatType.Party, Hale, "while it was a bubble");
        Frames(2);
        plugin.Panels.Raise(Convs.Party);
        Frames(4);
        Ok("tabbed out: a popout you come back to shows what's new", pop.NewFrom?.Text == "while it was a bubble", pop.NewFrom?.Text);
        w.TogglePop(Convs.Party);
        w.Open(Convs.Company);
        Frames(3);
        TestLeftOff(stream);
    }

    private void TestLeftOff(StreamView stream)
    {
        const string Hale = "Hale Winter";
        const string Button = "Whereyouleftoff";
        var w = plugin.Window;
        bool Shows() => Paint.Letters().Contains(Button);
        void Park()
        {
            ImGui.GetIO().AddMousePosEvent(890, 20);
            Frames(2);
        }

        Ok("left off: no button without a line", !Shows());
        w.Open(Convs.Near);
        Frames(3);
        for (var i = 0; i < 25; i++)
            Say(XivChatType.FreeCompany, i % 2 == 0 ? Hale : "Juno Farrow", "a long evening, part " + i);
        w.Open(Convs.Company);
        Park();
        Frames(30);
        Ok("left off: a button when the line is further up", Shows() && !Paint.Letters().Contains("part0"));
        Shot("38-left-off");
        var at = LineOf(Button);
        ClickOn(at.X + 6, at.Y + 8);
        Park();
        Ok("left off: it goes to the line", Paint.Letters() is var up && up.Contains("part0") && up.Contains("New"));
        Shot("39-left-off-there");
        Frames(30);
        Ok("left off: once seen, the button is gone", !Shows());
        stream.ScrollToEnd();
        Frames(6);
        Ok("left off: also back at the end", !Shows());

        w.Open(Convs.Near);
        Say(XivChatType.FreeCompany, Hale, "only one");
        w.Open(Convs.Company);
        Park();
        Frames(4);
        Ok("left off: not when the line is already there", !Shows() && Paint.Letters().Contains("New"));
        plugin.Absence.InFront = () => false;
        Frames(40);
        for (var i = 0; i < 20; i++)
        {
            Say(XivChatType.FreeCompany, Hale, "tabbed out, part " + i);
            Frames(2);
        }
        Frames(30);
        plugin.Absence.InFront = () => true;
        Frames(3);
        Ok("left off: after a while tabbed out too", Shows());
        Say(XivChatType.FreeCompany, plugin.PlayerName, "caught up");
        Frames(4);
        Ok("left off: answering takes the button away", !Shows());

        void Miss(string text)
        {
            w.Open(Convs.Near);
            for (var i = 0; i < 25; i++)
                Say(XivChatType.FreeCompany, i % 2 == 0 ? Hale : "Juno Farrow", text + i);
            w.Open(Convs.Company);
            Park();
            Frames(6);
        }
        Miss("once more, part ");
        Ok("left off: back for the next ones", Shows());
        at = LineOf(Button);
        ClickOn(at.X + Draw.Size("Where you left off").X + 36, at.Y + 8);
        Park();
        Ok(
            "left off: the cross dismisses it, and stays where you are",
            !Shows() && stream.NewFrom is not null && !Paint.Letters().Contains("part0") && Paint.Letters().Contains("part24")
        );
        Miss("and again, part ");
        Ok("left off: only that one", Shows());
    }
}
