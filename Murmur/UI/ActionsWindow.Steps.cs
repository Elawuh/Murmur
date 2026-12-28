using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

// The lines of an action one below the other, each to change, drag or take away.
public sealed partial class ActionsWindow
{
    // Kept in a field: ImGui calls it from native code, so it must never be collected.
    private static readonly ImGui.ImGuiInputTextCallbackDelegate skip = (ref ImGuiInputTextCallbackData _) => 0;

    // Another number makes new text boxes, so that none goes on with what an earlier line had.
    private int step,
        carried = -1,
        round;

    // Whether the line being typed in had something before this key.
    private bool typed;

    private static int Start(CustomCommand c, int line)
    {
        var at = 0;
        for (var i = 0; i < line; i++)
            at = c.Text.IndexOf('\n', at) is >= 0 and var end ? end + 1 : c.Text.Length;
        return at;
    }

    private static int LineAt(CustomCommand c, int at) => c.Text.AsSpan(0, Math.Clamp(at, 0, c.Text.Length)).Count('\n');

    private void Steps(CustomCommand c, float foot)
    {
        using var all = ImRaii.Child(
            "steps",
            new Vector2(0, Math.Max(UI.Draw.Px(40), ImGui.GetContentRegionAvail().Y - foot)),
            false,
            ImGuiWindowFlags.NoBackground
        );
        if (!all)
            return;
        using var boxes = ImRaii.PushId(round);
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0, UI.Draw.Px(4)));
        var lines = c.Text.ReplaceLineEndings("\n").Split('\n').ToList();
        if (typeOn && goTo >= 0)
            step = LineAt(c, goTo);
        var (height, top) = (UI.Draw.Px(32), ImGui.GetCursorScreenPos().Y);
        System.Action? then = null;
        for (var i = 0; i < lines.Count; i++)
            Step(c, lines, i, height, ref then);
        if (carried >= 0)
            Carry(c, lines, top, height + UI.Draw.Px(4));
        then?.Invoke();
    }

    private void Step(CustomCommand c, List<string> lines, int i, float height, ref System.Action? then)
    {
        using var id = ImRaii.PushId(i);
        var (t, at, wide) = (plugin.Theme, ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail().X);
        var end = at + new Vector2(wide, height);
        var hover = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && ImGui.IsMouseHoveringRect(at, end);
        UI.Draw.List.AddRectFilled(at, end, Theme.Alpha(t.Raise, carried == i || hover ? 0.95f : 0.6f), UI.Draw.Px(9));

        var side = UI.Draw.Px(22);
        ImGui.InvisibleButton("grip", new Vector2(UI.Draw.Px(18), height));
        if (ImGui.IsItemHovered())
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNs);
        // It stays the same one while its place changes.
        if (carried < 0 && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            carried = i;
        var grip = Theme.Alpha(t.Dim, hover || carried == i ? 0.9f : 0.35f);
        UI.Draw.Icon(FontAwesomeIcon.GripVertical, at + new Vector2(UI.Draw.Px(11), height / 2), grip, UI.Draw.Px(10));
        Face(lines[i], at + new Vector2(UI.Draw.Px(31), height / 2), UI.Draw.Px(18));

        ImGui.SetCursorScreenPos(at + new Vector2(UI.Draw.Px(42), (height - ImGui.GetFrameHeight()) / 2));
        ImGui.SetNextItemWidth(wide - UI.Draw.Px(42) - side - UI.Draw.Px(plugin.Commands.Missing(lines[i]) ? 28 : 8));
        if (typeOn && step == i)
        {
            ImGui.SetKeyboardFocusHere();
            typeOn = false;
        }

        var line = lines[i];
        bool entered;
        using (ImRaii.PushColor(ImGuiCol.FrameBg, 0).Push(ImGuiCol.FrameBgHovered, 0).Push(ImGuiCol.FrameBgActive, 0))
            entered = ImGui.InputTextWithHint(
                "##line",
                "A message or a /command",
                ref line,
                400,
                ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.CallbackAlways | Offering,
                step == i ? callback : skip
            );
        var active = ImGui.IsItemActive();
        if (active)
        {
            step = i;
            if (ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.V, false) && UI.Draw.Paste().Trim() is var many && many.Contains('\n'))
                then = () => Several(c, lines, i, many);
            else if (line != lines[i])
                Put(line);
            else if (line.Length == 0 && lines.Count > 1 && ImGui.IsKeyPressed(ImGuiKey.Backspace, false) && !typed)
                then = () => Drop(c, lines, i, true);
            typed = line.Length > 0;
        }

        if (entered)
            then = () =>
            {
                caret = Start(c, i) + line.Length;
                lines.Insert(i + 1, "");
                Set(c, lines);
                round++;
                (step, goTo, typeOn) = (i + 1, Start(c, i + 1), true);
            };
        Saved();
        if (Offer("step" + i, line, caret - Start(c, i), active, at, new Vector2(wide, height)) is { } picked)
            then = () =>
            {
                Put(picked.Line);
                round++;
                (step, caret, goTo, typeOn) = (i, Start(c, i) + picked.At, Start(c, i) + picked.At, true);
                plugin.SaveQuietly();
            };

        Warn(line, new Vector2(end.X - side - UI.Draw.Px(18), at.Y + (height / 2)));
        if (lines.Count > 1 || line.Length > 0)
        {
            ImGui.SetCursorScreenPos(new Vector2(end.X - side - UI.Draw.Px(5), at.Y + ((height - side) / 2)));
            if (UI.Draw.IconButton("away", FontAwesomeIcon.Times, "Take it out", side, UI.Draw.Px(10), hover ? t.Dim : 0, t.Line))
                then = () => Drop(c, lines, i, false);
        }

        ImGui.SetCursorScreenPos(at);
        ImGui.Dummy(new Vector2(wide, height));

        void Put(string now)
        {
            lines[i] = now;
            Set(c, lines);
        }
    }

    private static void Set(CustomCommand c, List<string> lines) => c.Text = string.Join('\n', lines);

    private void Drop(CustomCommand c, List<string> lines, int i, bool goOn)
    {
        lines.RemoveAt(i);
        Set(c, lines);
        round++;
        step = Math.Clamp(i - (goOn ? 1 : 0), 0, Math.Max(0, lines.Count - 1));
        caret = Start(c, step) + (lines.Count > 0 ? lines[step].Length : 0);
        if (goOn)
            (goTo, typeOn) = (caret, true);
        plugin.SaveQuietly();
    }

    // The box would put them all on one line.
    private void Several(CustomCommand c, List<string> lines, int i, string pasted)
    {
        var more = pasted.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines[i].Trim().Length == 0)
            lines.RemoveAt(i--);
        lines.InsertRange(i + 1, more);
        Set(c, lines);
        round++;
        step = i + more.Count;
        (caret, goTo, typeOn) = (Start(c, step) + lines[step].Length, Start(c, step) + lines[step].Length, true);
        plugin.SaveQuietly();
    }

    private void Carry(CustomCommand c, List<string> lines, float top, float each)
    {
        var to = Math.Clamp((int)MathF.Floor((ImGui.GetMousePos().Y - top) / each), 0, lines.Count - 1);
        if (carried < lines.Count && to != carried)
        {
            var line = lines[carried];
            lines.RemoveAt(carried);
            lines.Insert(to, line);
            Set(c, lines);
            (carried, step) = (to, to);
        }

        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
            return;
        carried = -1;
        plugin.SaveQuietly();
    }
}
