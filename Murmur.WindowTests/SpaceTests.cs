using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestSpaceBefore()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        w.Open(Convs.Home);
        void Try(string what, string typed, string goes, Chan stays = Chan.Say)
        {
            w.Input.SetTarget(Target.Say);
            Clear();
            Type(typed);
            Frames(2);
            sent.Clear();
            Press(ImGuiKey.Enter);
            Frames(3);
            Ok("space before /: " + what, sent.SequenceEqual([goes]) && w.Input.Target.Chan == stays, string.Join(" | ", sent));
        }

        Ok("space before /: means text unless switched off", new Murmur.Configuration().SpaceIsText);
        Try("is said", " /wave hello", "/say /wave hello");
        Try("no channel either", " /p hello", "/say /p hello");
        Try("a real one still works", "/wave", "/wave");
        c.SpaceIsText = false;
        Try("switched off", " /wave", "/wave");
        c.SpaceIsText = true;

        // The second part starts with what looks like a command.
        w.Input.SetTarget(Target.Say);
        Clear();
        c.NumberParts = false;
        var room = plugin.Outbox.Budget(Target.Say);
        Paste(new string('w', room - 12) + " /shrug and more");
        Frames(2);
        sent.Clear();
        Press(ImGuiKey.Enter);
        Frames(3);
        plugin.Outbox.GetType().GetProperty("LastSent")!.SetValue(plugin.Outbox, DateTime.UtcNow.AddMinutes(-1));
        Press(ImGuiKey.Enter);
        Frames(3);
        Ok(
            "space before /: the next part of a long message isn't a command",
            sent.Count == 2 && sent[1] == "/say /shrug and more",
            string.Join(" | ", sent.Select(s => s[..Math.Min(30, s.Length)]))
        );
        c.NumberParts = true;
        Clear();
        Paste(" /p first\n/p second");
        Ok("space before /: a macro stays one", w.Input.Parts() is ["/p first", "/p second"], string.Join(" | ", w.Input.Parts()));
        Clear();
    }

    private readonly List<uint> heard = [];

    private void TestTypingSound()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        void Wait()
        {
            Thread.Sleep(300);
            Frames(3);
        }

        w.Open(Convs.Home);
        w.Input.SetTarget(Target.Say);
        Press(ImGuiKey.Escape);
        Frames(3);
        Wait();
        heard.Clear();
        w.Input.Focus();
        Frames(4);
        Wait();
        Ok("typing sound: once when it starts", heard is [35], string.Join(" ", heard));
        c.KeepFocus = true;
        Type("hello");
        Press(ImGuiKey.Enter);
        Frames(6);
        Wait();
        Ok("typing sound: none between messages", heard is [35] && w.Input.Active, string.Join(" ", heard));
        Press(ImGuiKey.Escape);
        Frames(3);
        Wait();
        Ok("typing sound: and when it stops", heard is [35, 3], string.Join(" ", heard));
        c.TypingSounds = false;
        w.Input.Focus();
        Frames(4);
        Press(ImGuiKey.Escape);
        Frames(3);
        Wait();
        Ok("typing sound: can be off", heard.Count == 2, string.Join(" ", heard));
        c.TypingSounds = true;
    }

    // Dalamud's own scale makes text bigger than the size its font was made in.
    private void TestScale()
    {
        foreach (var scale in new[] { 1f, 1.4f, 1.5f, 2f })
        {
            ImGui.GetIO().FontGlobalScale = scale;
            var off = new Dictionary<string, Vector2>();
            alsoDraw = () =>
            {
                var list = ImGui.GetForegroundDrawList();
                Murmur.UI.Draw.Target = list;
                void Look(string what, Vector2 wanted, Action draw)
                {
                    var from = list.VtxBuffer.Size;
                    draw();
                    var all = Enumerable.Range(from, list.VtxBuffer.Size - from).Select(i => list.VtxBuffer[i].Pos).ToList();
                    off[what] = ((all.Aggregate(Vector2.Min) + all.Aggregate(Vector2.Max)) / 2) - wanted;
                }

                var (at, box) = (new Vector2(200, 200), new Vector2(40, 60));
                Look("a line", new Vector2(0, 230), () => Murmur.UI.Draw.Text(new Vector2(0, Murmur.UI.Draw.Top(230)), 0xFFFFFFFF, "H"));
                Look("a letter", at + (box / 2), () => Murmur.UI.Draw.Centred(at, box, 0xFFFFFFFF, "H"));
                Look("an icon", at, () => Murmur.UI.Draw.Icon(Dalamud.Interface.FontAwesomeIcon.Globe, at, 0xFFFFFFFF, 20));
                Murmur.UI.Draw.Target = null;
            };
            Frames(1);
            alsoDraw = null;
            off["a line"] = off["a line"] with { X = 0 };
            Ok(
                $"scale {scale}: letters are in the middle",
                off.Values.All(o => Math.Abs(o.X) < 1.1f && Math.Abs(o.Y) < 1.1f),
                string.Join(", ", off.Select(o => $"{o.Key} {o.Value}"))
            );
        }

        // The font size 18 in Dalamud's settings.
        ImGui.GetIO().FontGlobalScale = 1.5f;
        plugin.Restyle();
        ImGui.SetWindowPos(plugin.Window.WindowName, new Vector2(20, 20));
        ImGui.SetWindowSize(plugin.Window.WindowName, new Vector2(620, 520));
        FillChat();
        plugin.Window.Open(Convs.Home);
        Frames(20);
        Shot("98-scale-150");
        ImGui.GetIO().FontGlobalScale = 1;
        Frames(2);
    }
}
