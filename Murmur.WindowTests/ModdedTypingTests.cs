using Dalamud.Bindings.ImGui;

public sealed unsafe partial class WindowTests
{
    // The same marks in the list that opens while typing.
    private void TestModdedTyped(Action later, Func<int> asked)
    {
        var (w, c) = (plugin.Window, plugin.Config);
        string Over(string typed, string command)
        {
            Press(ImGuiKey.Escape);
            ImGui.GetIO().AddMousePosEvent(5, 5);
            Frames(4);
            w.Focus(null, "");
            Frames(3);
            w.Input.SetText("", 0);
            Frames(2);
            Type(typed);
            Frames(3);
            Thread.Sleep(30);
            Frames(3);
            Shot($"62m-modded-list{typed[1..]}{(c.ModdedEmotes ? "" : "-off")}");
            var at = LineOf(command);
            ImGui.GetIO().AddMousePosEvent(at.X + 2, at.Y + 6);
            Frames(4);
            return Paint.Letters().Replace("\n", " ");
        }

        var before = asked();
        later();
        var tip = Over("/danc", "/dance");
        Shot("62l-modded-typing");
        Ok("modded while typing: says which mod", tip.Contains("LanternDance:animation,sound") && tip.Contains("Press"), tip);
        Ok("modded while typing: asked once", asked() == before + 1, asked() - before);
        tip = Over("/bo", "/bow");
        Ok("modded while typing: not for the others", !tip.Contains("LanternDance:") && asked() == before + 1, tip);
        c.ModdedEmotes = false;
        tip = Over("/danc", "/dance");
        Ok("modded while typing: goes with the setting", !tip.Contains("LanternDance:"), tip);
        Press(ImGuiKey.Escape);
        w.Input.SetText("", 0);
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Frames(4);
        c.ModdedEmotes = true;
    }
}
