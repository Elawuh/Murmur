using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestHeldEnter()
    {
        var input = plugin.Window.Input;
        plugin.Compose.IsOpen = false;
        Frames(3);
        input.Focus();
        Frames(4);
        for (var i = 0; i < 24; i++)
            Type("a long story that goes on and on until it needs a few messages ");
        Frames(3);
        var (parts, before) = (input.Parts().Count, sent.Count);
        var last = typeof(Outbox).GetProperty("LastSent")!;
        ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, true);
        Frames(120);
        Ok("holding Enter doesn't send every part at once", parts > 3 && sent.Count == before + 1, $"{sent.Count - before} of {parts}");
        plugin.Config.HeldPause = 60;
        last.SetValue(plugin.Outbox, DateTime.Now.AddSeconds(-30));
        Frames(60);
        Ok("the pause can be set", sent.Count == before + 1, sent.Count - before);
        plugin.Config.HeldPause = 1;
        last.SetValue(plugin.Outbox, DateTime.Now.AddSeconds(-1));
        Frames(120);
        Ok("the next one goes after a second", sent.Count == before + 2, sent.Count - before);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, false);
        Frames(4);
        last.SetValue(plugin.Outbox, DateTime.Now.AddSeconds(-1));
        Frames(60);
        Ok("letting go stops it and keeps the rest", sent.Count == before + 2 && input.Parts().Count == parts - 2, sent.Count - before);
        Press(ImGuiKey.Enter);
        Ok("a new press doesn't wait", sent.Count == before + 3, sent.Count - before);
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.A);
        Press(ImGuiKey.Backspace);
        Ok("and the rest can be cleared", input.Text == "", input.Text);
        Frames(3);
        plugin.Compose.Open();
        Frames(6);
        for (var i = 0; i < 24; i++)
            Type("a long story that goes on and on until it needs a few messages ");
        before = sent.Count;
        var io = ImGui.GetIO();
        foreach (var k in new[] { ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Enter })
            io.AddKeyEvent(k, true);
        Frames(60);
        Ok("long post: holding Ctrl+Enter waits too", sent.Count == before + 1, sent.Count - before);
        last.SetValue(plugin.Outbox, DateTime.Now.AddSeconds(-1));
        Frames(60);
        Ok("long post: and then sends the next one", sent.Count == before + 2, sent.Count - before);
        foreach (var k in new[] { ImGuiKey.Enter, ImGuiKey.ModCtrl, ImGuiKey.LeftCtrl })
            io.AddKeyEvent(k, false);
        Frames(3);
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.A);
        Press(ImGuiKey.Backspace);
        Ok("long post: the rest can be cleared", input.Text == "", input.Text);
    }

    private void TestPerformancePage()
    {
        var state = OtherPlugins.State;
        OtherPlugins.State = n => n == "LightlessSync" ? PluginState.On : PluginState.Missing;
        SettingsPage("Performance");
        Shot("performance");
        var page = Paint.Letters();
        Ok("performance: says what a frame costs", page.Contains("msofeachframe") && plugin.Cost.Milliseconds >= 0, page);
        Ok("performance: sync switches show with a sync plugin on", page.Contains("Syncpairs") && page.Contains("AnimationsandVFX"), page);
        OtherPlugins.State = _ => PluginState.Off;
        Frames(3);
        page = Paint.Letters();
        Ok("performance: and not without", !page.Contains("AnimationsandVFX") && page.Contains("Nearbyplayers"), page);
        OtherPlugins.State = state;
        Frames(2);
    }
}
