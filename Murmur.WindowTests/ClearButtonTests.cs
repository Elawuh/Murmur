using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestClearButton()
    {
        var input = plugin.Window.Input;
        plugin.Window.Open(Convs.Home);
        plugin.Window.Focus(null, "");
        Frames(3);
        Clear();

        // Along the bar, leftwards from Send.
        Vector2? Cross()
        {
            Frames(2);
            if (Paint.Find("Send") is not { } send)
                return null;
            for (var x = send.X - 8; x > send.X - 130; x -= 4)
            {
                ImGui.GetIO().AddMousePosEvent(x, send.Y + 6);
                Frames(2);
                if (Paint.Letters().Contains("Clearthetext"))
                    return new Vector2(x - 4, send.Y + 6);
            }
            return null;
        }

        Ok("clear button: not in an empty box", Cross() is null);
        const string Words = "meet at the fountain";
        Type(Words);
        var at = Cross();
        Ok("clear button: there once something is typed", at is not null);
        Shot("72-clear-button");
        if (at is not { } a)
            return;
        var before = sent.Count;
        ClickOn(a.X, a.Y);
        Frames(4);
        Ok("clear button: empties the box and sends nothing", Text() == "" && sent.Count == before, Text());
        Ok("clear button: ready to type again", input.Active);
        Hold(ImGuiKey.LeftCtrl, ImGuiKey.ModCtrl, ImGuiKey.Z);
        Frames(3);
        Ok("clear button: Ctrl+Z brings it back", Text() == Words, Text());

        Type(" and then the lamps went out one by one, until only the kettle was left, muttering to itself in the dark");
        if (Cross() is { } b)
            ClickOn(b.X, b.Y);
        Frames(4);
        Ok("clear button: a long one too", Text() == "" && input.Active, Text());
        Type("new words");
        Ok("clear button: typing goes on from nothing", Text() == "new words", Text());
        Clear();
    }
}
