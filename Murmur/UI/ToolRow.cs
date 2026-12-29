using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Murmur.Core;

namespace Murmur.UI;

public sealed record Tool(string Id, FontAwesomeIcon Icon, string Tip, System.Action Do)
{
    public bool Lit { get; init; }

    public uint? Colour { get; init; }

    public float Px { get; init; } = 12;
}

// The buttons along the top. Their order and pins are the same for the main window and the popouts.
public sealed class ToolRow(Plugin plugin)
{
    // What a narrow window goes without, first to last.
    private static readonly string[] Spare = ["through", "lock", "logs", "names", "afk", "duel", "fold", "pop", "only"];

    private string dragged = "";

    private List<string> Pinned => plugin.Config.PinnedTools ??= ["find", "hide"];

    // Where the button for clicking through was drawn, and how big.
    public (Vector2 At, float Side) Through { get; private set; }

    public Tool ClickThrough(Dock? popout)
    {
        var on = popout?.ClickThrough ?? plugin.Config.ClickThrough;
        return new(
            "through",
            FontAwesomeIcon.MousePointer,
            on ? "The mouse goes through this window. Click to stop that" : "Let the mouse through to the game",
            () =>
            {
                if (popout is null)
                    plugin.Config.ClickThrough = !on;
                else
                    popout.ClickThrough = !on;
                plugin.SaveQuietly();
            }
        )
        {
            Lit = on,
            Colour = on ? plugin.Theme.Accent : plugin.Theme.Dim,
            Px = 11,
        };
    }

    // The ones that do the same wherever they are.
    public IEnumerable<Tool> Shared(string conv, ChatInput input, System.Action logs, Dock? popout = null)
    {
        var t = plugin.Theme;
        yield return new("duel", FontAwesomeIcon.Dice, "Death roll", () => plugin.Duel.Open());
        var away = plugin.Standing.Now.Away;
        yield return new("afk", FontAwesomeIcon.Moon, away ? "You're marked as away. Click to be back" : "Mark yourself as away", () =>
        {
            if (plugin.Outbox.Send(away ? "/afk off" : "/afk on", Target.Say) is { } problem)
                input.Fail(problem);
        }) { Lit = away, Colour = away ? t.Accent : t.Dim };
        yield return new("logs", FontAwesomeIcon.Book, "Chat logs", logs) { Px = 11 };
        var hiding = plugin.Config.HideNames;
        yield return new(
            "names",
            FontAwesomeIcon.UserSecret,
            hiding ? "Names are hidden. Click to show them" : "Hide names, for a screenshot",
            () => plugin.HideNames(!hiding)
        )
        {
            Lit = hiding,
            Colour = hiding ? t.Accent : t.Dim,
        };
        var locked = popout?.Locked ?? plugin.Config.Locked;
        yield return new(
            "lock",
            locked ? FontAwesomeIcon.Lock : FontAwesomeIcon.LockOpen,
            locked ? "This window is locked in place. Click to unlock it" : "Lock this window in place",
            () =>
            {
                if (popout is null)
                    plugin.Config.Locked = !locked;
                else
                    popout.Locked = !locked;
                plugin.SaveQuietly();
            }
        )
        {
            Lit = locked,
            Colour = locked ? t.Accent : t.Dim,
            Px = 11,
        };
        if (conv == Convs.Party && plugin.Standing.Now.InParty)
            yield return new("party", FontAwesomeIcon.SignOutAlt, "Leave the party…", () => plugin.Window.Ask("leaveparty"));
        if (conv != Convs.Novice)
            yield break;
        if (plugin.Standing.Now.InNovice)
            yield return new("novice", FontAwesomeIcon.SignOutAlt, "Leave the Novice Network…", () => plugin.Window.Ask("leave"));
        else
            yield return new("novice", FontAwesomeIcon.SignInAlt, "Join the Novice Network", () => plugin.Standing.JoinNovice())
            {
                Colour = t.Accent,
            };
    }

    // From right to left. A lit one is switched on, so it stays in reach while the row is folded. Returns where the row starts.
    public float Draw(List<Tool> all, Vector2 origin, float width, float height, float side, float fade, bool folds, ref bool folded)
    {
        var t = plugin.Theme;
        var step = side + UI.Draw.Px(2);
        var y = origin.Y + ((height - side) / 2);
        var x = origin.X + width - side - UI.Draw.Px(5);
        var few = folded;
        var tools = folds ? Ordered(all).Where(o => !few || o.Lit || Pinned.Contains(o.Id)).ToList() : all;
        if (folds)
        {
            var most = (int)((width - UI.Draw.Px(75)) / step) - 1;
            foreach (var kept in new[] { false, true })
            foreach (var id in Spare)
                if (tools.Count > most)
                    tools.RemoveAll(o => o.Id == id && !o.Lit && Pinned.Contains(id) == kept);
        }

        var right = x + step;
        foreach (var o in tools)
        {
            ImGui.SetCursorPos(new Vector2(x, y));
            if (o.Id == "through")
                Through = (ImGui.GetCursorScreenPos(), side);
            var pinned = Pinned.Contains(o.Id);
            var tip = folds ? $"{o.Tip}\nRight-click to {(pinned ? "unpin" : "pin")}, drag to move" : o.Tip;
            var hit = UI.Draw.IconButton(o.Id, o.Icon, tip, side, UI.Draw.Px(o.Px), o.Colour ?? t.Dim, t.Raise, fade);
            if (folds && ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                if (pinned)
                    Pinned.Remove(o.Id);
                else
                    Pinned.Add(o.Id);
                plugin.SaveQuietly();
            }

            if (folds && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
                dragged = o.Id;
            if (hit && dragged.Length == 0)
                o.Do();
            x -= step;
        }

        Drag(all, tools, ImGui.GetWindowPos().X + right, step);
        if (folds)
        {
            ImGui.SetCursorPos(new Vector2(x, y));
            var (icon, tip) = folded
                ? (FontAwesomeIcon.ChevronLeft, "Show every button")
                : (FontAwesomeIcon.ChevronRight, "Show only pinned buttons");
            if (UI.Draw.IconButton("tools", icon, tip, side, UI.Draw.Px(9), t.Dim, t.Raise, fade))
            {
                folded = !folded;
                plugin.SaveQuietly();
            }
            x -= step;
        }

        return x + step;
    }

    // The player's own order, once they have dragged one. New ones go where they are by default.
    private List<Tool> Ordered(List<Tool> all)
    {
        if (plugin.Config.ToolOrder is not { } order)
            return all;
        for (var i = 0; i < all.Count; i++)
            if (!order.Contains(all[i].Id))
                order.Insert(i == 0 ? 0 : order.IndexOf(all[i - 1].Id) + 1, all[i].Id);
        return all.OrderBy(o => order.IndexOf(o.Id)).ToList();
    }

    private void Drag(List<Tool> all, List<Tool> shown, float right, float step)
    {
        if (dragged.Length == 0)
            return;
        var at = Math.Clamp((int)MathF.Floor((right - ImGui.GetMousePos().X) / step), 0, Math.Max(0, shown.Count - 1));
        if (shown.Exists(o => o.Id == dragged) && shown[at].Id != dragged)
        {
            var order = plugin.Config.ToolOrder ??= all.ConvertAll(o => o.Id);
            var to = order.IndexOf(shown[at].Id);
            order.Remove(dragged);
            order.Insert(to, dragged);
        }

        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
            return;
        dragged = "";
        plugin.SaveQuietly();
    }
}
