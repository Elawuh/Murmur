using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed record Tool(string Id, FontAwesomeIcon Icon, string Tip, System.Action Do)
{
    public bool Lit { get; init; }

    public uint? Colour { get; init; }

    public float Px { get; init; } = 12;

    // Instead of the icon, given its place, size and how much it shows.
    public System.Action<Vector2, float, float>? Picture { get; init; }

    // Behind a small arrow next to it.
    public System.Action? More { get; init; }
}

// The buttons along the top. Their order and pins are the same for the main window and the popouts.
public sealed class ToolRow(Plugin plugin)
{
    // What a narrow window goes without, first to last.
    private static readonly string[] Spare = ["through", "silent", "lock", "logs", "names", "afk", "duel", "fold", "pop", "only"];

    // Those that can be taken away.
    public static readonly (string Id, string Name, FontAwesomeIcon Icon)[] Buttons =
    [
        ("find", "Search", FontAwesomeIcon.Search),
        ("hide", "Minimise", FontAwesomeIcon.Minus),
        ("only", "Show one player", FontAwesomeIcon.Filter),
        ("pop", "Pop out", FontAwesomeIcon.ExternalLinkAlt),
        ("fold", "Collapse", FontAwesomeIcon.ChevronUp),
        ("duel", "Death roll", FontAwesomeIcon.Dice),
        ("afk", "Away", FontAwesomeIcon.Moon),
        ("silent", "Silent emotes", FontAwesomeIcon.EyeSlash),
        ("logs", "Chat logs", FontAwesomeIcon.Book),
        ("names", "Hide names", FontAwesomeIcon.UserSecret),
        ("lock", "Lock", FontAwesomeIcon.Lock),
        ("through", "Click through", FontAwesomeIcon.MousePointer),
        ("party", "Leave party", FontAwesomeIcon.SignOutAlt),
        ("novice", "Novice Network", FontAwesomeIcon.SignInAlt),
    ];

    private const string More = "\nRight-click for options, drag to move";

    private string dragged = "",
        chosen = "",
        folderName = "";
    private BarButton? opened;
    private Vector2 below;
    private ChatInput? input;

    private List<string> Pinned => plugin.Config.PinnedTools ??= ["find", "hide"];

    // Where the button for clicking through was drawn, and how big.
    public (Vector2 At, float Side) Through { get; private set; }

    public Tool ClickThrough(Dock? popout)
    {
        var on = popout?.ClickThrough ?? plugin.Config.ClickThrough;
        return new("through", FontAwesomeIcon.MousePointer, on ? "Stop clicking through" : "Click through to the game", () =>
        {
            if (popout is null)
                plugin.Config.ClickThrough = !on;
            else
                popout.ClickThrough = !on;
            plugin.SaveQuietly();
        })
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
        var rolling = plugin.Duel.IsOpen;
        yield return new("duel", FontAwesomeIcon.Dice, "Death roll", plugin.Duel.OpenOrClose)
        {
            Lit = rolling,
            Colour = rolling ? t.Accent : t.Dim,
        };
        var away = plugin.Standing.Now.Away;
        yield return new("afk", FontAwesomeIcon.Moon, away ? "Stop being away" : "Mark yourself as away", () =>
        {
            if (plugin.Outbox.Send(away ? "/afk off" : "/afk on", Target.Say) is { } problem)
                input.Fail(problem);
        }) { Lit = away, Colour = away ? t.Accent : t.Dim };
        var silent = plugin.Standing.Now.Silent;
        yield return new("silent", FontAwesomeIcon.EyeSlash, silent ? "Show your emotes in chat" : "Keep your emotes out of chat", () =>
        {
            if (plugin.Standing.SilentEmotes(plugin, !silent) is { } problem)
                input.Fail(problem);
        }) { Lit = silent, Colour = silent ? t.Accent : t.Dim };
        yield return new("logs", FontAwesomeIcon.Book, "Chat logs", logs) { Px = 11 };
        var hiding = plugin.Config.HideNames;
        yield return new("names", FontAwesomeIcon.UserSecret, hiding ? "Show names" : "Hide names", () => plugin.HideNames(!hiding))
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
        this.input = input;
        foreach (var b in plugin.Buttons.Showing(plugin.Config.Bar))
            yield return plugin.Buttons.Tool(b, input, Open);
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
        var (thin, few) = (UI.Draw.Px(10), folded);
        var every = all;
        all = all.FindAll(o => !Removed(o, folds));
        var tools = folds ? Ordered(all).Where(o => !few || o.Lit || Pinned.Contains(o.Id)).ToList() : all;
        if (folds)
        {
            var arrows = tools.Count(o => o.More is not null) * thin;
            var most = (int)((width - UI.Draw.Px(75) - arrows) / step) - 1;
            if (tools.Count > most)
                Spared(tools, most);
        }

        var middles = new List<float>();
        foreach (var o in tools)
        {
            if (o.More is { } more)
            {
                x -= thin;
                ImGui.SetCursorPos(new Vector2(x + side, y));
                if (Arrow(o.Id, new Vector2(thin, side), fade))
                {
                    below = ImGui.GetWindowPos() + new Vector2(x, y + side + UI.Draw.Px(4));
                    more();
                }
            }

            middles.Add(ImGui.GetWindowPos().X + x + (side / 2));
            ImGui.SetCursorPos(new Vector2(x, y));
            if (o.Id == "through")
                Through = (ImGui.GetCursorScreenPos(), side);
            var place = ImGui.GetCursorScreenPos();
            var hit = UI.Draw.IconButton(
                o.Id,
                o.Icon,
                o.Tip,
                side,
                UI.Draw.Px(o.Px),
                o.Picture is null ? o.Colour ?? t.Dim : 0,
                t.Raise,
                fade,
                folds ? More : ""
            );
            var size = UI.Draw.Px(16);
            o.Picture?.Invoke(UI.Draw.Round(place + new Vector2((side - size) / 2)), size, fade);
            if (folds && ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                chosen = o.Id;
                ImGui.OpenPopup("tool");
            }

            if (folds && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
                dragged = o.Id;
            if (hit && dragged.Length == 0)
            {
                below = place + new Vector2(0, side + UI.Draw.Px(4));
                o.Do();
            }

            x -= step;
        }

        Menu();
        FolderMenu(every);
        Drag(all, tools, middles);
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

    private bool Arrow(string id, Vector2 size, float fade)
    {
        var (t, at) = (plugin.Theme, ImGui.GetCursorScreenPos());
        var hit = ImGui.InvisibleButton("more" + id, size);
        var hover = ImGui.IsItemHovered();
        if (hover)
        {
            UI.Draw.List.AddRectFilled(at, at + size, Theme.Alpha(t.Raise, fade), UI.Draw.Px(4));
            UI.Draw.Tip("More");
        }

        UI.Draw.Icon(FontAwesomeIcon.CaretDown, at + (size / 2), Theme.Alpha(hover ? t.Ink : t.Dim, fade), UI.Draw.Px(8));
        return hit;
    }

    private void Spared(List<Tool> tools, int most)
    {
        foreach (var kept in new[] { false, true })
        foreach (var id in Spare)
            if (tools.Count > most)
                tools.RemoveAll(o => o.Id == id && !o.Lit && Pinned.Contains(id) == kept);
        while (tools.Count > most && tools.FindLastIndex(o => o.Id.StartsWith(BarButtons.Own)) is >= 0 and var last)
            tools.RemoveAt(last);
    }

    // While one of these is on, its button is the way back.
    private bool Removed(Tool o, bool folders = true) =>
        (plugin.Config.HiddenTools.Contains(o.Id) || (folders && BarButtons.HasTool(plugin.Config.Bar, o.Id) is not null))
        && !(o.Lit && o.Id is ("through" or "find" or "only"));

    private void Open(BarButton folder)
    {
        opened = folder;
        ImGui.OpenPopup("folder");
    }

    private void FolderMenu(List<Tool> tools)
    {
        using var pad = Padding();
        ImGui.SetNextWindowPos(below, ImGuiCond.Appearing);
        OwnButtons.Limit();
        using var menu = ImRaii.Popup("folder");
        if (!menu || opened is null || input is null)
            return;
        plugin.Buttons.Inside(opened, tools, input);
        Screens.KeepMenu();
    }

    private static IDisposable Padding() =>
        ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(8)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)));

    private void Menu()
    {
        using var pad = Padding();
        using var menu = ImRaii.Popup("tool");
        if (!menu)
            return;
        var pinned = Pinned.Contains(chosen);
        if (ImGui.Selectable(pinned ? "Unpin" : "Pin"))
        {
            if (pinned)
                Pinned.Remove(chosen);
            else
                Pinned.Add(chosen);
            plugin.SaveQuietly();
        }

        var bar = plugin.Config.Bar;
        var own = BarButtons.All(bar).FirstOrDefault(b => b.Id == chosen);
        if (own is not null && ImGui.Selectable("Edit…"))
            plugin.ActionEditor.Open(own);
        if (chosen != BarButtons.Others)
            MoveMenu(own);
        if (own is not null)
        {
            if (ImGui.Selectable(own.Folder ? "Remove with what's in it" : "Remove"))
                Forget(own);
        }
        else if (Buttons.Any(n => n.Id == chosen))
        {
            if (ImGui.Selectable("Remove"))
            {
                plugin.Config.HiddenTools.Add(chosen);
                plugin.SaveQuietly();
            }
        }

        if (Buttons.Where(b => plugin.Config.HiddenTools.Contains(b.Id)).ToList() is { Count: > 0 } removed)
        {
            using var back = ImRaii.Menu("Add back");
            if (back)
                foreach (var (id, name, _) in removed)
                    if (ImGui.MenuItem(name))
                    {
                        plugin.Config.HiddenTools.Remove(id);
                        plugin.SaveQuietly();
                    }
        }

        ImGui.Separator();
        if (ImGui.Selectable("New button…"))
            plugin.ActionEditor.NewButton();
        Screens.KeepMenu();
    }

    // Into a folder, or a new one.
    private void MoveMenu(BarButton? own)
    {
        using var menu = ImRaii.Menu("Folder");
        if (!menu)
            return;
        var bar = plugin.Config.Bar;
        foreach (var f in BarButtons.All(bar).Where(f => f.Folder && (own is null || BarButtons.Fits(own, f))).ToList())
        {
            using var id = ImRaii.PushId(f.Id);
            if (ImGui.MenuItem(plugin.Buttons.Title(f)))
                Into(f);
        }

        ImGui.SetNextItemWidth(UI.Draw.Px(130));
        var done = ImGui.InputTextWithHint("##new", "New folder", ref folderName, 24, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        done |= ImGui.Button("Add");
        if (!done || folderName.Trim() is not { Length: > 0 } name)
            return;
        folderName = "";
        Into(BarButtons.Add(bar, new BarButton { Folder = true, Name = name }));
        ImGui.CloseCurrentPopup();

        void Into(BarButton folder)
        {
            if (own is null)
                BarButtons.Add(bar, new BarButton { Tool = chosen }, folder);
            else
                BarButtons.Put(bar, own, folder);
            plugin.SaveQuietly();
        }
    }

    private void Forget(BarButton b)
    {
        BarButtons.Remove(plugin.Config.Bar, b);
        foreach (var gone in BarButtons.All([b]))
        {
            Pinned.Remove(gone.Id);
            plugin.Config.ToolOrder?.Remove(gone.Id);
        }

        plugin.SaveQuietly();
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

    private void Drag(List<Tool> all, List<Tool> shown, List<float> middles)
    {
        if (dragged.Length == 0)
            return;
        var mouse = ImGui.GetMousePos().X;
        var at = middles.Count == 0 ? 0 : middles.IndexOf(middles.MinBy(m => Math.Abs(m - mouse)));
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
