using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Murmur.Store;

namespace Murmur.UI;

// Text that is selected with the mouse, to copy it.
public sealed partial class StreamView
{
    // By message, as lines are made anew now and then. A name can get longer then, by a mark for a friend.
    private readonly record struct End(ChatMessage Message, bool Head, int At, int Name)
    {
        public int In(Letters l) => Name > 0 && At >= Name ? At - Name + l.Name : At;
    }

    private End? from,
        to;
    private bool dragging,
        follow,
        taken,
        found,
        copyHeld;
    private Vector2 pressedAt;
    private (Line Line, bool Head, Letters Letters, Vector2 At, float Away)? closest;
    private readonly Dictionary<Line, (End? From, End? To)> selected = [];

    // While something is being typed. SelectKeys has them for the rest of the time.
    public static Func<bool> CopyKeys = () => ImGui.GetIO().KeyCtrl && ImGui.IsKeyDown(ImGuiKey.C);

    private bool Selecting => selected.Count > 0;

    // The chat stays where it is until the text is copied or let go.
    private bool Holding => dragging || (Selecting && !taken);
    private float heldAt;

    private void Deselect()
    {
        (from, to, dragging, taken) = (null, null, false, false);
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

        // Away from the chat, the keys are the game's even with something still highlighted.
        var ours = Selecting && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        var typed = ours && CopyKeys();
        var copies = typed && !copyHeld;
        copyHeld = typed;
        if (!ours)
            return;
        Game.SelectKeys.Want();
        var key = Game.SelectKeys.Take();
        if (key == VirtualKey.ESCAPE)
            Deselect();
        else if (key == VirtualKey.A)
            SelectAll();
        else if (copies || key == VirtualKey.C)
            Take(SelectedText());
    }

    private void SelectAll()
    {
        var (first, last) = (blocks[0], blocks[^1]);
        (from, to, dragging, taken) = (
            new End(first.First, first.Head is not null, 0, 0),
            new End(last.Lines[^1].Message, false, int.MaxValue, 0),
            false,
            false
        );
        Mark();
    }

    private void Take(string text)
    {
        UI.Draw.Copy(text);
        taken = true;
        (said, saidUntil) = ("Copied", DateTime.UtcNow.AddSeconds(1.5));
    }

    // Whether to stay here instead of following the newest message.
    private bool Hold(float end)
    {
        if (toBottom || !Holding || !(follow || atEnd))
            return false;
        var at = ImGui.GetScrollY();
        // Scrolling up is leaving the end on purpose.
        if (follow && at < heldAt - 1)
        {
            follow = false;
            return false;
        }

        (follow, glide, heldAt) = (true, 0, at);
        if (end - ImGui.GetWindowHeight() <= at + UI.Draw.Px(6))
            behind = 0;
        return true;
    }

    private static IEnumerable<Line> LinesOf(Block b) => b.Head is { } head ? b.Lines.Prepend(head) : b.Lines;

    // Which part of each line is between the two ends.
    private void Mark()
    {
        selected.Clear();
        if (from is not { } a || to is not { } z || a == z)
            return;
        var all = blocks.SelectMany(b => LinesOf(b).Select(l => (Line: l, Head: l == b.Head))).ToList();
        var (i, j) = (Find(a), Find(z));
        if (i < 0 || j < 0)
        {
            Deselect();
            return;
        }

        if (i > j || (i == j && a.At > z.At))
            (i, j, a, z) = (j, i, z, a);
        for (var n = i; n <= j; n++)
            selected[all[n].Line] = (n == i ? a : null, n == j ? z : null);

        int Find(End e)
        {
            var at = all.FindIndex(l => l.Head == e.Head && l.Line.All.Contains(e.Message));
            return at >= 0 ? at : all.FindIndex(l => l.Line.All.Contains(e.Message));
        }
    }

    private static (int From, int To) PartOf((End? From, End? To) part, Letters l) =>
        (part.From?.In(l) ?? 0, Math.Min(part.To?.In(l) ?? int.MaxValue, l.Cells.Count));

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
            End Spot(int n) => new(l.Message, l == b.Head, n, there.Name);
            from = to = Spot(there.Nearest(mouse - at));
            if (ImGui.GetIO().MouseClickedCount[0] == 2 && there.Word(mouse - at) is var word && word.To > word.From)
            {
                (from, to, dragging) = (Spot(word.From), Spot(word.To), false);
                Mark();
            }
            else if (ImGui.GetIO().MouseClickedCount[0] == 3)
            {
                (from, to, dragging) = (
                    new End(b.First, b.Head is not null, 0, 0),
                    new End(b.Lines[^1].Message, false, int.MaxValue, 0),
                    false
                );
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
                closest = (l, l == b.Head, Read(l, p), new Vector2(mouse.X, y) - at, away);
            found = name && closest?.Line == l && away == 0;
        }

        if (!selected.TryGetValue(l, out var ends))
            return;
        var letters = Read(l, p);
        var part = PartOf(ends, letters);
        var colour = Theme.Alpha(b.Right ? b.Ink : plugin.Theme.Ink, 0.25f);
        var (row, left, right) = (-1, 0f, 0f);
        for (var i = part.From; i < part.To; i++)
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
        KeepDragging();
        if (follow && !Holding)
            (follow, toBottom) = (false, true);
    }

    private void KeepDragging()
    {
        if (!dragging)
            return;
        // Between two messages it is the one that is nearer.
        if (closest is { } c)
        {
            to = new End(c.Line.Message, c.Head, c.Letters.Nearest(c.At), c.Letters.Name);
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
    private string TextOf(Block b, Line l, (End? From, End? To) ends, bool said)
    {
        // Its letters are the other way around on the screen.
        if (l.Turned)
            return TimeBefore(b, b.Lines.IndexOf(l), l.Message)
                + (said && l == b.Lines[0] && b.Head is null ? $"{l.Message.Name}: {l.Message.Text}" : l.Message.Said);
        var letters = l.Letters ?? Read(l, Params(b, l, Math.Max(1, l.Size.X + 1)));
        var part = PartOf(ends, letters);
        return letters.Text(part.From, part.To, said);
    }
}
