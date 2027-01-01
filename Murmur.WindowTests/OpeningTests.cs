using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    // What brings the chat back where it hides, and for how long.
    private void TestOpening(Func<bool> seen)
    {
        var (c, w) = (plugin.Config, plugin.Window);
        var (preview, hud) = (c.PreviewSeconds, hudUp);
        void Wait(double seconds)
        {
            for (var until = DateTime.Now.AddSeconds(seconds); DateTime.Now < until; )
                Frames(1);
        }
        void Talk(XivChatType type, string name = "Hale Winter")
        {
            Say(type, name, "is anyone there?");
            Frames(4);
        }

        Ok("opening: nothing but Enter does until you choose", c is { OpensFor.Count: 0, StaysOpen: 2, StayWithGameChat: false });
        (c.PreviewSeconds, c.HideInFights, during) = (1, true, ConditionFlag.InCombat);
        c.OpensFor = [Convs.Party, Sources.Tells];
        ImGui.GetIO().AddMousePosEvent(-1, -1);
        // The mouse was just on it.
        Wait(0.6);
        Talk(XivChatType.Say);
        Ok("opening: not for other channels", !seen());
        Talk(XivChatType.Party);
        Ok("opening: for a message in one of yours", seen() && !w.Input.Active);
        Wait(2.3);
        Ok("opening: and it goes after", !seen());
        c.PreviewSeconds = 3;
        Talk(XivChatType.TellIncoming);
        Wait(2.3);
        Ok("opening: with as long to read as a preview", seen());
        Wait(1.2);
        Ok("opening: and no longer", !seen());
        (c.HideNames, c.HideTells) = (true, true);
        Talk(XivChatType.TellIncoming);
        Ok("opening: not for tells that are hidden", !seen());
        (c.HideNames, c.HideTells, c.PreviewSeconds) = (false, false, 1);

        c.StaysOpen = 0;
        w.Focus(null, "");
        Frames(4);
        Press(ImGuiKey.Escape);
        ImGui.GetIO().AddMousePosEvent(-1, -1);
        Wait(2.6);
        Ok("opening: until it's over", seen());
        during = null;
        Frames(4);
        during = ConditionFlag.InCombat;
        Frames(4);
        Ok("opening: and the next one starts anew", !seen());
        c.StaysOpen = 2;
        c.HideInFights = false;

        (during, hudUp, gameChat) = (ConditionFlag.OccupiedInCutSceneEvent, false, false);
        Frames(4);
        Talk(XivChatType.Party);
        Ok("opening: not in a cutscene without chat", !seen());
        gameChat = true;
        Frames(4);
        Ok("opening: nor late", !seen());
        Talk(XivChatType.Party);
        Ok("opening: in one with chat it does", seen());
        Wait(2.3);
        c.StayWithGameChat = true;
        Frames(4);
        Ok("opening: or it stays there", seen() && plugin.TakesInput);
        gameChat = false;
        Frames(4);
        Ok("opening: and only there", !seen());

        (during, hudUp, gameChat) = (null, hud, true);
        plugin.Settings.IsOpen = true;
        SettingsPage("Hiding and duties");
        ImGui.GetIO().AddMousePosEvent(380, 400);
        Frames(2);
        for (var i = 0; i < 40 && !Paint.Letters().Contains("Staysopen"); i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, -1);
            Frames(2);
        }

        var shown = Paint.Letters();
        Ok(
            "opening: it is all in the settings",
            shown.Contains("Exceptwherethere'schat")
                && shown.Contains("Opensfor")
                && shown.Contains("Party,Tells")
                && shown.Contains("2seconds"),
            shown
        );
        Shot("43d-opening");
        var opens = LineOf("Opensfor");
        ClickOn(opens.X + 150, opens.Y + 8);
        Frames(4);
        Shot("43e-opens-for");
        Ok("opening: the channels are there to tick", Paint.Letters().Contains("Novice") && Paint.Letters().Contains("Emote"));
        Press(ImGuiKey.Escape);
        plugin.Settings.IsOpen = false;
        (c.PreviewSeconds, c.StayWithGameChat, c.OpensFor) = (preview, false, []);
        plugin.Previews.Drop(_ => true);
        Frames(4);
    }
}
