using Dalamud.Bindings.ImGui;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    // Whether your own emotes are written in chat, which the game itself never shows.
    private void TestSilentLog(Action<bool> set)
    {
        var w = plugin.Window;
        w.Open(Convs.Home);
        void Soon()
        {
            Thread.Sleep(550);
            Frames(3);
        }
        set(false);
        Soon();
        Ok("silent: off", !plugin.Standing.Now.Silent);
        set(true);
        Soon();
        Shot("109-silent");
        Ok("silent: noticed", plugin.Standing.Now.Silent);
        var count = sent.Count;
        var no = plugin.Standing.SilentEmotes(plugin, false);
        Frames(3);
        Ok("silent: switched with the game's command", no is null && sent.Count == count + 1 && raw == "/emotelog on", raw);
        set(false);
        Soon();
        TestHomeMenu();
    }

    // What the game answers to that is a system message, which Home only shows when asked.
    private void TestHomeMenu()
    {
        var (w, was) = (plugin.Window, plugin.Config.HomeFrom!.ToList());
        plugin.ShowInHome("log:system", false);
        Say(Dalamud.Game.Text.XivChatType.SystemMessage, "", "Log messages for emotes enabled.");
        w.Open(Convs.Log);
        Frames(4);
        var home = () => plugin.Store.Get(Convs.Home).Any(m => m.Text.StartsWith("Log messages for"));
        Ok("home menu: not there at first", !home());
        void Choose(string option)
        {
            var line = LineOf("Logmessagesforemotesenabled");
            ClickOn(line.X + 20, line.Y + 8, 1);
            Frames(3);
            Shot("110-home-menu");
            var at = LineOf(option);
            ClickOn(at.X + 10, at.Y + 6);
            Frames(4);
        }
        Choose("ShowinHome(Systemmessages)");
        Ok("home menu: there now", home() && Kind.Has(plugin.Config.HomeFrom!, "log:system"), string.Join(",", plugin.Config.HomeFrom!));
        Choose("LeaveoutofHome(Systemmessages)");
        Ok("home menu: and out again", !home());
        plugin.Config.HomeFrom = was;
        plugin.ShowInHome("log:system", Kind.Has(was, "log:system"));
        w.Open(Convs.Home);
        Frames(3);
    }
}
