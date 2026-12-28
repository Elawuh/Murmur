using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class ChatWindow
{
    // What a narrow window goes without, first to last.
    private static readonly string[] Spare = ["logs", "names", "afk", "duel", "pop", "only"];

    private List<string> Pinned => plugin.Config.PinnedTools ??= ["find", "hide"];

    private string dragged = "";

    // The player's own order, once they have dragged one. New ones go where they are by default.
    private List<Tool> Ordered()
    {
        var all = Tools().ToList();
        if (plugin.Config.ToolOrder is not { } order)
            return all;
        for (var i = 0; i < all.Count; i++)
            if (!order.Contains(all[i].Id))
                order.Insert(i == 0 ? 0 : order.IndexOf(all[i - 1].Id) + 1, all[i].Id);
        return all.OrderBy(o => order.IndexOf(o.Id)).ToList();
    }

    private void Drag(List<Tool> shown, float right, float step)
    {
        if (dragged.Length == 0)
            return;
        var at = Math.Clamp((int)MathF.Floor((right - ImGui.GetMousePos().X) / step), 0, shown.Count - 1);
        if (shown.Exists(o => o.Id == dragged) && shown[at].Id != dragged)
        {
            var order = plugin.Config.ToolOrder ??= Tools().Select(o => o.Id).ToList();
            var to = order.IndexOf(shown[at].Id);
            order.Remove(dragged);
            order.Insert(to, dragged);
        }

        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
            return;
        dragged = "";
        plugin.SaveQuietly();
    }

    // From right to left. A lit one is switched on, so it stays in reach while the row is folded.
    private IEnumerable<Tool> Tools()
    {
        var t = plugin.Theme;
        var searching = finding || only is not null;
        yield return new(
            "find",
            searching ? FontAwesomeIcon.Times : FontAwesomeIcon.Search,
            only is not null ? "Show everyone again"
                : finding ? "Close search"
                : "Search messages",
            () =>
            {
                if (searching)
                    CloseFind();
                else
                    finding = focusFind = true;
            }
        )
        {
            Lit = searching,
        };
        if (finding)
            yield break;

        yield return new("hide", FontAwesomeIcon.Minus, "Hide the chat. Enter brings it back", Tuck);
        if (Small)
        {
            yield return new("full", FontAwesomeIcon.ExpandAlt, "Full chat for the rest of this duty", () => leftDuty = true) { Px = 11 };
            yield break;
        }

        yield return new("only", FontAwesomeIcon.Filter, "Show only one player", () => popup = "people")
        {
            Lit = only is not null,
            Colour = only is null ? t.Dim : t.Accent,
        };
        if (only is not null)
            yield break;

        if (View is not (Convs.Home or Convs.Log or Convs.Battle))
            yield return new("pop", FontAwesomeIcon.ExternalLinkAlt, "Pop out", () => TogglePop(View));
        yield return new("duel", FontAwesomeIcon.Dice, "Death roll", () => plugin.Duel.Open());
        var away = plugin.Standing.Now.Away;
        yield return new("afk", FontAwesomeIcon.Moon, away ? "You're marked as away. Click to be back" : "Mark yourself as away", () =>
        {
            if (plugin.Outbox.Send(away ? "/afk off" : "/afk on", Target.Say) is { } problem)
                Input.Fail(problem);
        }) { Lit = away, Colour = away ? t.Accent : t.Dim };
        yield return new("logs", FontAwesomeIcon.Book, "Chat logs", () => plugin.Logs.OpenLogs()) { Px = 11 };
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
        if (View == Convs.Party && plugin.Standing.Now.InParty)
            yield return new("party", FontAwesomeIcon.SignOutAlt, "Leave the party…", () => popup = "leaveparty");
        if (View != Convs.Novice)
            yield break;
        if (plugin.Standing.Now.InNovice)
            yield return new("novice", FontAwesomeIcon.SignOutAlt, "Leave the Novice Network…", () => popup = "leave");
        else
            yield return new("novice", FontAwesomeIcon.SignInAlt, "Join the Novice Network", () => plugin.Standing.JoinNovice())
            {
                Colour = t.Accent,
            };
    }

    // Returns where the row starts.
    private float DrawTools(Vector2 origin, float width, float height)
    {
        var t = plugin.Theme;
        var c = plugin.Config;
        var side = UI.Draw.Px(22);
        var step = side + UI.Draw.Px(2);
        var y = origin.Y + ((height - side) / 2);
        var x = origin.X + width - side - UI.Draw.Px(5);
        var folds = !finding && !Small && only is null;
        var tools = (folds ? Ordered() : Tools()).Where(o => !folds || !c.ToolsFolded || o.Lit || Pinned.Contains(o.Id)).ToList();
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

        Drag(tools, ImGui.GetWindowPos().X + right, step);
        if (folds)
        {
            ImGui.SetCursorPos(new Vector2(x, y));
            var (icon, tip) = c.ToolsFolded
                ? (FontAwesomeIcon.ChevronLeft, "Show every button")
                : (FontAwesomeIcon.ChevronRight, "Show only pinned buttons");
            if (UI.Draw.IconButton("tools", icon, tip, side, UI.Draw.Px(9), t.Dim, t.Raise, fade))
            {
                c.ToolsFolded = !c.ToolsFolded;
                plugin.SaveQuietly();
            }
            x -= step;
        }

        return x + step;
    }

    private sealed record Tool(string Id, FontAwesomeIcon Icon, string Tip, System.Action Do)
    {
        public bool Lit { get; init; }

        public uint? Colour { get; init; }

        public float Px { get; init; } = 12;
    }
}
