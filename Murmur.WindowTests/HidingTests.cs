using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    public enum Flags
    {
        Paused = 4,
        Other = 8,
    }

    public sealed class Called
    {
        private string Say(string a) => "one " + a;

        private string Say(int a) => "number " + a;

        private string Say(string a, string b) => a + b;

        private string Say(string a, int b) => $"{a}{b}!";
    }

    // Starts in group pose, with the chat shown there.
    private void TestHiding()
    {
        var (config, w) = (plugin.Config, plugin.Window);
        posing = false;
        Frames(3);
        bool Seen() => Paint.Letters().Trim().Length > 0;
        Ok("hiding: it is there", Seen());

        (during, gameChat) = (ConditionFlag.OccupiedInCutSceneEvent, false);
        Frames(4);
        Ok("hiding: away in a cutscene", !Seen());
        Ok("hiding: where the keys stay the game's", !plugin.TakesInput);
        config.HideInCutscenes = false;
        Frames(4);
        Ok("hiding: or not", Seen() && plugin.TakesInput);
        config.HideInCutscenes = true;
        gameChat = true;
        Frames(4);
        Ok("hiding: in one with chat it is away too", !Seen());
        Ok("hiding: where Enter is ours", plugin.TakesInput);
        w.Focus(null, "");
        Frames(4);
        Ok("hiding: and brings it up there", w.Input.Active && Seen());
        Type("said in a cutscene");
        gameChat = false;
        Frames(4);
        Ok("hiding: gone again when the chat is", !Seen() && !plugin.TakesInput);
        gameChat = true;
        Frames(4);
        during = null;
        Frames(4);
        Ok("hiding: what was typed is still there after", Seen() && Text() == "said in a cutscene", Text());
        w.Input.SetText("", 0);
        Press(ImGuiKey.Escape);
        ImGui.GetIO().AddMousePosEvent(-1, -1);
        Frames(4);

        during = ConditionFlag.InCombat;
        Frames(4);
        Ok("hiding: it stays in a fight", Seen());
        config.HideInFights = true;
        Frames(4);
        Ok("hiding: unless you don't want it", !Seen());
        Ok("hiding: but Enter is still ours", plugin.TakesInput);
        w.Focus(null, "");
        Frames(4);
        Ok("hiding: and brings it up", w.Input.Active && Seen());
        Press(ImGuiKey.Escape);
        ImGui.GetIO().AddMousePosEvent(-1, -1);
        during = null;
        Frames(4);

        w.Focus(null, "");
        Frames(4);
        Type("in the middle of");
        during = ConditionFlag.InCombat;
        Frames(6);
        Ok("hiding: a fight doesn't take the text box away", w.Input.Active && Seen());
        Clear();
        Press(ImGuiKey.Escape);
        ImGui.GetIO().AddMousePosEvent(-1, -1);
        for (var until = DateTime.Now.AddSeconds(2.8); DateTime.Now < until; )
            Frames(1);
        Ok("hiding: it goes once you are done", !Seen());
        plugin.Settings.IsOpen = true;
        Frames(4);
        Ok("hiding: the settings stay open", Seen());
        SettingsPage("Hiding and duties");
        ImGui.GetIO().AddMousePosEvent(380, 400);
        Frames(2);
        for (var i = 0; i < 40 && !Paint.Letters().Contains("Withthegame'sinterface"); i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, -1);
            Frames(2);
        }

        Ok("hiding: each is in the settings", Paint.Letters().Contains("Incutscenes") && Paint.Letters().Contains("Infights"));
        Shot("43c-hide");
        plugin.Settings.IsOpen = false;
        during = null;
        config.HideInFights = false;
        Frames(4);
        Ok("hiding: and all is back after it", Seen());
        TestOpening(Seen);

        var c = new Called();
        for (var i = 0; i < 2; i++)
            Ok(
                "looking inside: the right method each time",
                SyncInside.Call(c, "Say", "a") is "one a"
                    && SyncInside.Call(c, "Say", 5) is "number 5"
                    && SyncInside.Call(c, "Say", "a", "b") is "ab"
                    && SyncInside.Call(c, "Say", "a", 2) is "a2!"
            );
        Ok("looking inside: the number of a name", SyncInside.ValueOf(typeof(Flags), "Paused") == 4);
    }
}
