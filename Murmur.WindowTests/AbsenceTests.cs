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
        w.TogglePop(Convs.Party);
        w.Open(Convs.Company);
        Frames(3);
    }
}
