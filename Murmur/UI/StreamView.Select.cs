using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;

namespace Murmur.UI;

// Text that is selected with the mouse, to copy it.
public sealed partial class StreamView
{
    private (Line Line, int At)? from,
        to;
    private bool dragging,
        found,
        copyHeld;
    private Vector2 pressedAt;
    private (Line Line, Letters Letters, Vector2 At, float Away)? closest;
    private readonly Dictionary<Line, (int From, int To)> selected = [];

    // The game has the keyboard unless something is being typed.
    public static Func<bool> CopyKeys = () =>
        (ImGui.GetIO().KeyCtrl && ImGui.IsKeyDown(ImGuiKey.C)) || (Svc.Keys[VirtualKey.CONTROL] && Svc.Keys[VirtualKey.C]);

    private bool Selecting => selected.Count > 0;

    private void Deselect()
    {
        (from, to, dragging) = (null, null, false);
        selected.Clear();
    }

    private void StartSelecting()
    {
        (found, closest) = (false, null);
        var io = ImGui.GetIO();
        // A menu may be about to copy it. Typing means that it is no longer about this.
        if (
            ImGui.IsMouseClicked(ImGuiMouseButton.Left)
            && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel)
        )
            Deselect();
        else if (Selecting && io.WantTextInput && (io.InputQueueCharacters.Size > 0 || io.KeyShift))
            Deselect();
        if (dragging || Selecting)
            Mark();

        var keys = Selecting && CopyKeys();
        if (keys && !copyHeld)
        {
            UI.Draw.Copy(SelectedText());
            (said, saidUntil) = ("Copied", DateTime.Now.AddSeconds(1.5));
        }

        copyHeld = keys;
    }

    private static IEnumerable<Line> LinesOf(Block b) => b.Head is { } head ? b.Lines.Prepend(head) : b.Lines;

    // Which part of each line is between the two ends.
    private void Mark()
    {
        selected.Clear();
        if (from is not { } a || to is not { } z || a == z)
            return;
        var all = blocks.SelectMany(LinesOf).ToList();
        var (i, j) = (all.IndexOf(a.Line), all.IndexOf(z.Line));
        if (i < 0 || j < 0)
        {
            Deselect();
            return;
        }

        if (i > j || (i == j && a.At > z.At))
            (i, j, a, z) = (j, i, z, a);
        for (var n = i; n <= j; n++)
            selected[all[n]] = (n == i ? a.At : 0, n == j ? z.At : int.MaxValue);
    }

    // Before a line is drawn, as this goes behind it.
    private void SelectIn(Block b, Line l, Vector2 at, SeStringDrawParams p, bool busy)
    {
        var mouse = ImGui.GetMousePos();
        var inside = mouse.X >= at.X && mouse.Y >= at.Y && mouse.X < at.X + l.Size.X && mouse.Y < at.Y + l.Size.Y;
        if (
            inside
            && !busy
            && ImGui.IsMouseClicked(ImGuiMouseButton.Left)
            && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)
        )
        {
            var there = Read(l, p);
            (dragging, found, pressedAt) = (true, true, mouse);
            var spot = there.Nearest(mouse - at);
            (from, to) = ((l, spot), (l, spot));
            if (ImGui.GetIO().MouseClickedCount[0] == 2 && there.Word(mouse - at) is var word && word.To > word.From)
            {
                (from, to, dragging) = ((l, word.From), (l, word.To), false);
                Mark();
            }
            else if (ImGui.GetIO().MouseClickedCount[0] == 3)
            {
                (from, to, dragging) = ((LinesOf(b).First(), 0), (b.Lines[^1], int.MaxValue), false);
                Mark();
            }
        }
        else if (dragging && !found && Vector2.Distance(mouse, pressedAt) > UI.Draw.Px(3))
        {
            // Also when the mouse is above or below what can be seen.
            var (top, low) = (ImGui.GetWindowPos().Y, ImGui.GetWindowPos().Y + ImGui.GetWindowHeight());
            var y = Math.Clamp(mouse.Y, top + 1, low - 1);
            var name = l == b.Head && !b.Below;
            var away = Math.Max(0, Math.Max(at.Y - y, y - at.Y - l.Size.Y + 1));
            if ((closest is null || away <= closest.Value.Away) && (!name || mouse.X < at.X + l.Size.X))
                closest = (l, Read(l, p), new Vector2(mouse.X, y) - at, away);
            found = name && closest?.Line == l && away == 0;
        }

        if (!selected.TryGetValue(l, out var part))
            return;
        var letters = Read(l, p);
        var colour = Theme.Alpha(b.Right ? b.Ink : plugin.Theme.Ink, 0.25f);
        var (row, left, right) = (-1, 0f, 0f);
        for (var i = part.From; i < Math.Min(part.To, letters.Cells.Count); i++)
        {
            var c = letters.Cells[i];
            if (c.Row != row)
            {
                Paint();
                (row, left, right) = (c.Row, c.From, c.To);
            }

            (left, right) = (Math.Min(left, c.From), Math.Max(right, c.To));
        }

        Paint();

        void Paint()
        {
            if (row >= 0 && right > left)
                ImGui
                    .GetWindowDrawList()
                    .AddRectFilled(
                        at + new Vector2(left - 1, row * letters.RowHeight),
                        at + new Vector2(right + 1, (row + 1) * letters.RowHeight),
                        colour,
                        UI.Draw.Px(2)
                    );
        }
    }

    private unsafe Letters Read(Line l, SeStringDrawParams p)
    {
        var look = new Letters.Look((nint)ImGui.GetFont().Handle, Fonts.Changes, ImGui.GetFontSize(), p.WrapWidth ?? 0);
        if (l.Letters is not { } known || known.Of != look)
            l.Letters = known = Letters.Read(l.Bytes, p with { FontSize = ImGui.GetFontSize() }, look, plugin.EmojiArt.DrawBars);
        return known;
    }

    // After the last line. Holding the mouse above or below goes on in that direction.
    private void StopSelecting()
    {
        if (!dragging)
            return;
        // Between two messages it is the one that is nearer.
        if (closest is { } c)
        {
            to = (c.Line, c.Letters.Nearest(c.At));
            Mark();
        }

        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            dragging = false;
            if (!Selecting)
                Deselect();
            return;
        }

        var (mouse, top) = (ImGui.GetMousePos().Y, ImGui.GetWindowPos().Y);
        var past = mouse < top ? mouse - top : Math.Max(0, mouse - top - ImGui.GetWindowHeight());
        if (past != 0 && closest is not null)
            pull = Math.Clamp(ImGui.GetScrollY() + (Math.Clamp(past, -60, 60) * ImGui.GetIO().DeltaTime * 12), 0, ImGui.GetScrollMaxY());
    }

    private string SelectedText()
    {
        var sb = new StringBuilder();
        foreach (var b in blocks)
        foreach (var l in LinesOf(b))
        {
            if (!selected.TryGetValue(l, out var part))
                continue;
            var said = Named(l.Message, b) && !l.Message.IsEmote;
            var text = TextOf(b, l, part, said);
            if (text.Length == 0)
                continue;
            sb.Append(text);
            sb.Append(l == b.Head && said ? ": " : "\n");
        }

        return sb.ToString().TrimEnd();
    }

    // One that was scrolled past may never have been looked at.
    private string TextOf(Block b, Line l, (int From, int To) part, bool said)
    {
        // Its letters are the other way around on the screen.
        if (l.Turned)
            return said && l == b.Lines[0] && b.Head is null ? $"{l.Message.Name}: {l.Message.Text}" : l.Message.Text;
        var letters = l.Letters ?? Read(l, Params(b, l, Math.Max(1, l.Size.X + 1)));
        return letters.Text(part.From, part.To, said);
    }
}
