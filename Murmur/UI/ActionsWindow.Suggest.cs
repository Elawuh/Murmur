using System.Numerics;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Text;

namespace Murmur.UI;

// Commands and emotes under the box a line is typed in, picked the same way as above the text box of the chat.
public sealed partial class ActionsWindow
{
    private const int MostOffers = 7;

    private const ImGuiInputTextFlags Offering = ImGuiInputTextFlags.CallbackCompletion | ImGuiInputTextFlags.CallbackHistory;

    private Completer.Result offers = Completer.Result.None;
    private int chosen = -1;
    private bool tabbed;

    // The box they are for and what was in front of the caret. Clicking into a box doesn't open them, picking one goes on.
    private string offeredIn = "",
        offeredFor = "",
        goesOn = "";

    // The line and the caret in it once something is picked. Right after the box was drawn.
    private (string Line, int At)? Offer(string box, string line, int at, bool active, Vector2 corner, Vector2 size)
    {
        var (tab, last) = (tabbed, offeredIn == box);
        tabbed = false;
        if (!active && !last)
            return null;
        at = Math.Clamp(at, 0, line.Length);
        if (active && (!last || line[..at] != offeredFor))
        {
            var known = last || goesOn == box;
            (offeredIn, offeredFor, goesOn, chosen) = (box, line[..at], "", -1);
            offers = known ? Offers(line[..at]) : Completer.Result.None;
        }

        if (!active)
            offeredIn = "";
        if (offers.Items.Count == 0)
            return null;

        if (active)
        {
            var move =
                ImGui.IsKeyPressed(ImGuiKey.DownArrow) ? 1
                : ImGui.IsKeyPressed(ImGuiKey.UpArrow) ? -1
                : 0;
            if (move != 0)
                chosen = chosen < 0 && move < 0 ? offers.Items.Count - 1 : (chosen + move + offers.Items.Count) % offers.Items.Count;
        }

        var enter = ImGui.IsKeyPressed(ImGuiKey.Enter, false) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter, false);
        var pick = tab ? Math.Max(0, chosen) : -1;
        if (enter)
            pick = chosen;
        // The box lets go of the keyboard on the click that picks one, so this is still drawn then.
        if (ShowOffers(corner, size) is { } clicked)
            pick = clicked;
        if (pick < 0)
            return null;
        var (s, start) = (offers.Items[pick], Math.Clamp(offers.Start, 0, at));
        (offers, offeredIn, goesOn) = (Completer.Result.None, "", box);
        var (insert, tail) = (s.Insert, line[at..]);
        if (insert.EndsWith("\" ") && tail.StartsWith('"'))
            tail = tail[1..];
        if (insert.EndsWith(' ') && tail.StartsWith(' '))
            insert = insert[..^1];
        return (line[..start] + insert + tail, start + insert.Length);
    }

    private Completer.Result Offers(string head)
    {
        var found = plugin.Window.Input.Offer(head);
        // An action can't run another one.
        if (page != Page.Buttons)
            found = found with { Items = [.. found.Items.Where(s => plugin.Commands.Find(s.Label) is null)] };
        return found.Items is [var only] && only.Insert.Trim() == head[found.Start..] ? Completer.Result.None : found;
    }

    private int? ShowOffers(Vector2 corner, Vector2 size)
    {
        var t = plugin.Theme;
        var (each, pad) = (UI.Draw.Px(26), UI.Draw.Px(5));
        var tall = (Math.Min(MostOffers, offers.Items.Count) * each) + (pad * 2);
        var screen = ImGui.GetWindowViewport();
        var below = corner.Y + size.Y + UI.Draw.Px(3);
        if (below + tall > screen.Pos.Y + screen.Size.Y)
            below = corner.Y - tall - UI.Draw.Px(3);
        ImGui.SetNextWindowViewport(screen.ID);
        ImGui.SetNextWindowPos(new Vector2(corner.X, below));
        ImGui.SetNextWindowSize(new Vector2(size.X, tall));
        using var style = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(pad))
            .Push(ImGuiStyleVar.WindowRounding, UI.Draw.Px(9))
            .Push(ImGuiStyleVar.WindowBorderSize, 1)
            .Push(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        using var colour = ImRaii.PushColor(ImGuiCol.WindowBg, t.Side).Push(ImGuiCol.Border, t.Line);
        int? hit = null;
        if (
            ImGui.Begin(
                "###MurmurOffers",
                ImGuiWindowFlags.NoTitleBar
                    | ImGuiWindowFlags.NoResize
                    | ImGuiWindowFlags.NoMove
                    | ImGuiWindowFlags.NoSavedSettings
                    | ImGuiWindowFlags.NoFocusOnAppearing
                    | ImGuiWindowFlags.NoNav
                    | ImGuiWindowFlags.NoDocking
            )
        )
        {
            ImGuiP.BringWindowToDisplayFront(ImGuiP.GetCurrentWindow());
            for (var i = 0; i < offers.Items.Count; i++)
            {
                var s = offers.Items[i];
                var from = ImGui.GetCursorScreenPos();
                var to = from + new Vector2(ImGui.GetContentRegionAvail().X, each);
                var hover = ImGui.IsMouseHoveringRect(from, to) && ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
                if (i == chosen || hover)
                    UI.Draw.List.AddRectFilled(from, to, t.Raise, UI.Draw.Px(6));
                if (i == chosen && (ImGui.IsKeyPressed(ImGuiKey.DownArrow) || ImGui.IsKeyPressed(ImGuiKey.UpArrow)))
                    ImGui.SetScrollFromPosY(from.Y - ImGui.GetWindowPos().Y + (each / 2));
                // On the press: letting go comes after the box has closed this.
                if (hover && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                    hit = i;
                Picker.Row(plugin, i, s.Icon, s.Label, s.Detail, s.From, 26, star: s.Kept);
            }
        }

        ImGui.End();
        return hit;
    }

    private int lineAt,
        lineTo = -1;

    private int LineCaret(ref ImGuiInputTextCallbackData data)
    {
        if (data.EventFlag == ImGuiInputTextFlags.CallbackCompletion)
            tabbed = true;
        // Focusing from code selects everything.
        if (lineTo >= 0)
        {
            var text = Encoding.UTF8.GetString(data.BufTextSpan);
            data.CursorPos =
                data.SelectionStart =
                data.SelectionEnd =
                    Encoding.UTF8.GetByteCount(text.AsSpan(0, Math.Min(lineTo, text.Length)));
            lineTo = -1;
        }

        lineAt = Encoding.UTF8.GetCharCount(data.BufTextSpan[..Math.Clamp(data.CursorPos, 0, data.BufTextLen)]);
        return 0;
    }
}
