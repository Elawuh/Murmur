using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestOutline()
    {
        var (c, input) = (plugin.Config, plugin.Window.Input);
        var (on, submit) = (c.TypingOutline, plugin.Outbox.Submit);
        plugin.Outbox.Submit = _ => { };
        plugin.Settings.IsOpen = false;
        plugin.Window.Open(Convs.Near);
        input.SetTarget(Target.Say);
        input.SetText("", 0);
        ImGui.GetIO().AddMousePosEvent(W - 5, 5);

        int Coloured()
        {
            var accent = ImGui.ColorConvertU32ToFloat4(plugin.Theme.Accent);
            var colour = new Vector3(accent.X, accent.Y, accent.Z);
            return Paint.Pixels(W, H).Count(p => Vector3.Distance(p, colour) < 0.05f);
        }

        void Typing(bool yes)
        {
            if (yes)
                input.Focus();
            else
                ImGuiP.ClearActiveID();
            Frames(4);
        }

        c.TypingOutline = false;
        Typing(false);
        var bare = Coloured();
        Typing(true);
        Ok("outline: none when off", input.Active && Math.Abs(Coloured() - bare) < 100, $"{bare} {Coloured()}");
        c.TypingOutline = true;
        Typing(true);
        var lined = Coloured();
        Ok("outline: around the box while typing", input.Active && lined > bare + 600, $"{bare} {lined}");
        Shot("outline-on");
        input.SetText("meet at the fountain", 20);
        Frames(3);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, true);
        var least = int.MaxValue;
        for (var i = 0; i < 12; i++)
        {
            Frames(1);
            least = Math.Min(least, Coloured());
            if (i == 2)
                ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, false);
        }

        Ok("outline: doesn't blink when you send", input.Text.Length == 0 && least > bare + 600, $"{bare} {least} '{input.Text}'");
        input.SetText(string.Join(' ', Enumerable.Repeat("the lanterns by the harbour are lit again", 4)), 5);
        Typing(true);
        Shot("outline-long");
        input.SetText("", 0);
        Typing(false);
        Ok("outline: gone when you stop", !input.Active && Math.Abs(Coloured() - bare) < 100, $"{bare} {Coloured()}");

        plugin.Compose.Open();
        Frames(6);
        var big = Coloured();
        Shot("outline-big");
        c.TypingOutline = false;
        Frames(2);
        Ok("outline: also in the bigger box", plugin.Compose.Active && big > Coloured() + 600, $"{big} {Coloured()}");
        plugin.Compose.IsOpen = false;
        Frames(3);
        (c.TypingOutline, plugin.Outbox.Submit) = (on, submit);
    }
}
