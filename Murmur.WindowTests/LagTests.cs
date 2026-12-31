using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private float frameTime = 1 / 60f;

    // When the game lags, everything typed since the last frame comes at once: Enter, and what is written after it.
    private void TestLag()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        var (keep, asTyped) = (c.KeepFocus, c.SwitchAsTyped);
        c.KeepFocus = true;
        w.Open(Convs.Home);
        w.Focus(null, "");
        Frames(6);
        Clear();

        // How many frames the game would have got the keys.
        int Lost(string line, string after)
        {
            var io = ImGui.GetIO();
            Type(line);
            io.AddKeyEvent(ImGuiKey.Enter, true);
            io.AddKeyEvent(ImGuiKey.Enter, false);
            foreach (var letter in after)
                io.AddInputCharacter(letter);
            var lost = 0;
            for (var i = 0; i < 14; i++)
            {
                Frames(1);
                lost += i > 0 && !ImGui.GetIO().WantTextInput ? 1 : 0;
            }

            return lost;
        }

        foreach (var typed in new[] { true, false })
        {
            c.SwitchAsTyped = typed;
            foreach (var (line, chan) in new[] { ("/p", Chan.Party), ("/s", Chan.Say), ("/fc", Chan.FreeCompany) })
            {
                var lost = Lost(line, "hello");
                Ok(
                    $"lag: nothing typed after {line} is lost",
                    lost == 0 && w.Input.Active && w.Input.Text == "hello" && w.Input.Target.Chan == chan,
                    $"{lost} frames without, '{w.Input.Text}' {w.Input.Target} {w.Input.Active}"
                );
                Clear();
            }

            var before = sent.Count;
            var gap = Lost("good evening", "and hello");
            Ok(
                "lag: nor after sending",
                gap == 0 && sent.Count == before + 1 && w.Input.Text == "and hello",
                $"{gap} frames without, '{w.Input.Text}', {sent.Count - before} sent"
            );
            Clear();
        }

        // Enter held down over frames so slow that it already counts as repeated.
        var count = sent.Count;
        foreach (var line in new[] { "/p", "one line" })
        {
            Type(line);
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, true);
            frameTime = 0.32f;
            Frames(6);
            frameTime = 1 / 60f;
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Enter, false);
            Frames(6);
            Ok(
                $"lag: a held Enter after '{line}' keeps typing",
                w.Input is { Active: true, HasText: false, Target.Chan: Chan.Party },
                w.Input.Text
            );
        }

        Ok("lag: and sends once", sent.Count == count + 1, sent.Count - count);

        // From a popout it goes on in the main window.
        w.Input.SetTarget(Target.Say);
        c.Popouts.Add(Convs.Party);
        plugin.SyncPopouts();
        Frames(4);
        var box = plugin.Panels.All[Convs.Party].Input;
        box.Focus();
        Frames(6);
        var off = Lost("/s", "hello");
        Ok(
            "lag: nor when it goes on in another window",
            off == 0 && w.Input is { Active: true, Text: "hello" } && !box.HasText,
            $"{off} frames without, '{w.Input.Text}' '{box.Text}' {w.Input.Active} {box.Active}"
        );
        Clear();
        c.Popouts.Remove(Convs.Party);
        plugin.SyncPopouts();

        c.KeepFocus = false;
        w.Focus(null, "");
        Frames(6);
        Type("bye");
        Press(ImGuiKey.Enter);
        Frames(6);
        Ok("lag: it still stops typing when that is wanted", !w.Input.Active && !ImGui.GetIO().WantTextInput && !w.Input.HasText);
        w.Focus(null, "");
        Frames(6);
        Press(ImGuiKey.Enter);
        Frames(6);
        Ok("lag: and with nothing written", !w.Input.Active && !ImGui.GetIO().WantTextInput);
        (c.KeepFocus, c.SwitchAsTyped) = (keep, asTyped);
        w.Input.SetTarget(Target.Say);
        Frames(3);
    }
}
