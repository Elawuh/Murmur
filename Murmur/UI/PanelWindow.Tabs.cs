using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class PanelWindow
{
    public static readonly (TabStyle Style, string Name)[] Styles =
    [
        (TabStyle.Row, "One row"),
        (TabStyle.Stacked, "Stacked rows"),
        (TabStyle.Icons, "Icons on the side"),
        (TabStyle.Side, "Names on the side"),
    ];

    // A line with a folder and no chat is the folder itself.
    private readonly record struct Cell(string Conv, Vector2 At, float Width, TabFolder? Folder = null, bool Hidden = false);

    private bool OffersTells(List<string> tabs) => !Folded && !LetsThrough && !plugin.HidesTells && tabs.Exists(Convs.IsTell);

    // One row wherever there is no room for anything else.
    private TabStyle StyleOf(DockPart leaf, List<string> tabs, Panel panel) =>
        tabs.Count < 2 || Folded || !tabs.Exists(Convs.IsTell) ? TabStyle.Row
        : plugin.Config.TellTabs == TabStyle.Icons && leaf.Size.X >= UI.Draw.Px(150) && leaf.Size.Y >= UI.Draw.Px(130) ? TabStyle.Icons
        : plugin.Config.TellTabs == TabStyle.Side && leaf.Size.X >= UI.Draw.Px(230) ? TabStyle.Side
        : plugin.Config.TellTabs == TabStyle.Stacked && leaf.Size.Y >= UI.Draw.Px(130) && !panel.Search.On ? TabStyle.Stacked
        : TabStyle.Row;

    // Someone's letter, or the icon of a chat, in front of the name.
    private static float FaceRoom => UI.Draw.Px(19);

    private bool Counts(string conv, string open) => plugin.Unseen(conv) > 0 && (Folded || conv != open || plugin.Waits(conv));

    private float BadgeRoom(string conv, string open) =>
        Counts(conv, open) ? UI.Draw.Size(Count(conv), true).X + UI.Draw.Px(10)
        : conv != open && plugin.Unanswered(conv) ? UI.Draw.Px(13)
        : 0;

    private void Tabs(DockPart leaf, List<string> tabs, string open, float room, float tall)
    {
        var gap = UI.Draw.Px(3);
        var pad = UI.Draw.Px(tabs.Count > 1 ? 7 : 6);
        var x = UI.Draw.Px(4);
        var plus = OffersTells(tabs) && room > UI.Draw.Px(110);
        if (plus)
            room -= tall + gap;
        float Badge(string c) => BadgeRoom(c, open);
        room -= gap * (tabs.Count - 1);
        var full = tabs.Sum(c => UI.Draw.Size(Names.Of(c)).X + (pad * 2) + Badge(c));
        var brief = tabs.Count > 1 && full > room;
        // Names are worth more than these.
        var face = tabs.Count > 1 && full + (tabs.Count * FaceRoom) <= room ? FaceRoom : 0;
        string Label(string c) =>
            brief && Convs.IsTell(c) && Convs.ReplyTarget(c) is { } who && !Names.Mask.On ? Names.Short(who.Name, who.World) : Names.Of(c);
        var wants = tabs.ConvertAll(c => UI.Draw.Size(Label(c)).X + (pad * 2) + Badge(c) + face);
        var most = room;
        for (var i = 0; i < 12 && wants.Sum(w => Math.Min(w, most)) > room; i++)
            most = Math.Max(
                room / tabs.Count,
                most - ((wants.Sum(w => Math.Min(w, most)) - room) / Math.Max(1, wants.Count(w => w >= most)))
            );
        var widths = tabs.Select((c, n) => Math.Min(wants[n], Math.Max(most, UI.Draw.Px(66) + Badge(c)))).ToList();
        var view = room + (gap * (tabs.Count - 1));
        var over = Math.Max(0, widths.Sum() + (gap * (tabs.Count - 1)) - view);
        var start = ImGui.GetWindowPos() + new Vector2(x, UI.Draw.Px(3));
        if (over > 0.5f)
        {
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(start, start + new Vector2(view, tall)))
                leaf.Scroll -= ImGui.GetIO().MouseWheel * UI.Draw.Px(50);
            if (leaf.Sighted != open)
            {
                leaf.Sighted = open;
                var n = tabs.IndexOf(open);
                var from = widths.Take(n).Sum() + (gap * n);
                leaf.Scroll = Math.Clamp(
                    leaf.Scroll,
                    from + widths[n] + UI.Draw.Px(12) - view,
                    Math.Max(from + widths[n] + UI.Draw.Px(12) - view, from - UI.Draw.Px(12))
                );
            }
        }

        leaf.Scroll = Math.Clamp(leaf.Scroll, 0, over);
        x -= leaf.Scroll;
        ImGui.PushClipRect(start - Vector2.One, start + new Vector2(view, tall) + Vector2.One, true);
        var (before, after) = (new OutOfView(), new OutOfView());
        var along = start.X - leaf.Scroll;
        for (var i = 0; i < tabs.Count; i++)
        {
            var middle = along + (widths[i] / 2);
            if (middle < start.X)
                before.Add(plugin, tabs[i]);
            else if (middle > start.X + view)
                after.Add(plugin, tabs[i]);
            along += widths[i] + gap;
        }

        var (left, right) = (start + new Vector2(UI.Draw.Px(6), tall / 2), start + new Vector2(view - UI.Draw.Px(6), tall / 2));
        var (more, less) = (over > 0.5f && leaf.Scroll < over - 1, over > 0.5f && leaf.Scroll > 1);
        // Before the tabs under them, so that these get the click.
        var onArrow = false;
        if (less)
            onArrow |= Jump(leaf, left, false, before, view);
        if (more)
            onArrow |= Jump(leaf, right, true, after, view);
        for (var i = 0; i < tabs.Count; i++)
        {
            Tab(
                leaf,
                tabs[i],
                open,
                new Vector2(x, UI.Draw.Px(3)),
                new Vector2(widths[i], tall),
                Label(tabs[i]),
                tabs.Count > 1,
                !onArrow,
                face > 0
            );
            x += widths[i] + gap;
        }

        ImGui.PopClipRect();
        if (plus)
            Plus(open, new Vector2(Math.Min(x, start.X - ImGui.GetWindowPos().X + view + gap), UI.Draw.Px(3)), tall);
        if (less)
            Edge(left, false, before);
        if (more)
            Edge(right, true, after);
    }

    // As many rows as it takes, the first one next to the buttons. What is too much scrolls below that one.
    private void Stacked(DockPart leaf, List<string> tabs, string open, float room, float tall)
    {
        var gap = UI.Draw.Px(3);
        var (left, full) = (UI.Draw.Px(4), leaf.Size.X - UI.Draw.Px(8));
        var plus = OffersTells(tabs);
        var most = Math.Max(1, (int)(((leaf.Size.Y * 0.4f) - Panels.Head) / (tall + gap)));
        var (spots, x, row, tight) = (new List<Cell>(), 0f, 0, false);
        Vector2 Next(float width, float least)
        {
            var end = row == 0 ? room : full;
            if (x + width > end && (x > 0 || end < least))
                (x, row) = (0, row + 1);
            var at = new Vector2(left + x, UI.Draw.Px(3) + (row * (tall + gap)));
            x += width + gap;
            return at;
        }

        // Where they don't all fit, the plus stays in sight and the arrows get room of their own.
        void Flow()
        {
            spots.Clear();
            (x, row) = (0, 0);
            foreach (var conv in tabs)
            {
                var want = Math.Min(full, UI.Draw.Size(Names.Of(conv)).X + UI.Draw.Px(14) + FaceRoom + BadgeRoom(conv, open));
                var at = Next(want, Math.Min(want, UI.Draw.Px(90)));
                spots.Add(new Cell(conv, at, Math.Min(want, row == 0 ? room : full)));
            }
        }

        Flow();
        var end = plus ? Next(tall, tall) : Vector2.Zero;
        if (row > most)
        {
            (tight, full) = (true, full - UI.Draw.Px(26));
            if (plus)
                room -= tall + gap;
            Flow();
            end = new Vector2(
                left + spots.Where(s => s.At.Y < tall).Select(s => s.At.X - left + s.Width + gap).DefaultIfEmpty(0).Max(),
                UI.Draw.Px(3)
            );
        }

        var step = tall + gap;
        var rows = Math.Min(row, most);
        leaf.Head = Panels.Head + (rows * step);
        foreach (var s in spots.Where(s => s.At.Y < step))
            Tab(leaf, s.Conv, open, s.At, new Vector2(s.Width, tall), Names.Of(s.Conv), true, true, true);
        if (plus && end.Y < step)
            Plus(open, end, tall);
        if (row == 0)
            return;
        var top = UI.Draw.Px(3) + step;
        Scrolling(
            leaf,
            spots.Where(s => s.At.Y >= step).ToList(),
            open,
            new Vector2(left, top),
            new Vector2(full + (tight ? UI.Draw.Px(26) : 0), (rows * step) - gap),
            (row * step) - gap,
            tall,
            tight ? UI.Draw.Px(26) : 0
        );
        if (plus && end.Y >= step)
            Plus(open, end, tall);
    }

    private float ListWidth(DockPart leaf, List<string> tabs) =>
        leaf.Style == TabStyle.Icons
            ? MathF.Round(UI.Draw.Px(36)) + 1
            : MathF.Round(
                Math.Clamp(
                    tabs.Max(c => UI.Draw.Size(Names.Of(c)).X)
                        + UI.Draw.Px(tabs.Exists(c => TabFolders.Of(plugin.Config.Folders, c) is not null) ? 53 : 44)
                        + FaceRoom,
                    UI.Draw.Px(90),
                    Math.Max(UI.Draw.Px(90), Math.Min(UI.Draw.Px(210), leaf.Size.X * 0.42f))
                )
            );

    private void List(DockPart leaf, List<string> tabs, string open)
    {
        using var id = ImRaii.PushId("list");
        var icons = leaf.Style == TabStyle.Icons;
        var (tall, gap, edge) = (UI.Draw.Px(icons ? 28 : 22), UI.Draw.Px(2), UI.Draw.Px(4));
        var wide = leaf.List - (2 * edge) - 1;
        var plus = OffersTells(tabs);
        var room = leaf.Size.Y - (2 * edge) - (plus ? tall + gap : 0);
        var (spots, lines) = (new List<Cell>(), 0);
        foreach (var row in TabFolders.Rows(tabs, plugin.Config.Folders))
        {
            var inside = !icons && row is { Folder: not null, IsHead: false } ? UI.Draw.Px(9) : 0;
            // One in a closed folder counts as being where the folder is.
            var at = new Vector2(edge + inside, edge + ((row.Hidden ? lines - 1 : lines) * (tall + gap)));
            spots.Add(new Cell(row.Conv, at, wide - inside, row.Folder, row.Hidden));
            if (!row.Hidden)
                lines++;
        }

        var all = (lines * (tall + gap)) - gap;
        Scrolling(leaf, spots, open, new Vector2(edge), new Vector2(wide, Math.Min(all, room)), all, tall);
        if (plus)
            Plus(open, new Vector2(edge, edge + Math.Min(all, room) + gap), tall);
        var line = ImGui.GetWindowPos() + new Vector2(leaf.List - 1, UI.Draw.Px(6));
        ImGui
            .GetWindowDrawList()
            .AddRectFilled(line, line + new Vector2(1, leaf.Size.Y - UI.Draw.Px(12)), Theme.Alpha(plugin.Theme.Ink, 0.14f * Fade));
    }

    // Who it is with, next to the list.
    private void Title(DockPart leaf, string open, float room, float tall)
    {
        var name = UI.Draw.Fit(Names.Of(open), Math.Max(1, room - UI.Draw.Px(6)));
        Tab(
            leaf,
            open,
            open,
            new Vector2(UI.Draw.Px(4), UI.Draw.Px(3)),
            new Vector2(UI.Draw.Size(name).X + UI.Draw.Px(12), tall),
            name,
            false,
            true
        );
    }

    // Tabs below each other, more of them than there is room for.
    private void Scrolling(
        DockPart leaf,
        List<Cell> spots,
        string open,
        Vector2 from,
        Vector2 size,
        float all,
        float tall,
        float gutter = 0
    )
    {
        var start = ImGui.GetWindowPos() + from;
        var over = Math.Max(0, all - size.Y);
        if (over > 0.5f && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(start, start + size))
            leaf.Scroll -= ImGui.GetIO().MouseWheel * UI.Draw.Px(50);
        if (leaf.Sighted != open)
        {
            leaf.Sighted = open;
            if (spots.FindIndex(s => s.Conv == open) is >= 0 and var n)
            {
                var y = spots[n].At.Y - from.Y;
                var low = y + tall + UI.Draw.Px(12) - size.Y;
                leaf.Scroll = Math.Clamp(leaf.Scroll, low, Math.Max(low, y - UI.Draw.Px(12)));
            }
        }

        leaf.Scroll = Math.Clamp(leaf.Scroll, 0, over);
        var (before, after) = (new OutOfView(), new OutOfView());
        foreach (var s in spots)
        {
            if (s.Conv.Length == 0)
                continue;
            var middle = s.At.Y - from.Y - leaf.Scroll + (tall / 2);
            if (middle < 0)
                before.Add(plugin, s.Conv);
            else if (middle > size.Y)
                after.Add(plugin, s.Conv);
        }

        var moved = leaf.Scroll;
        var (less, more) = (over > 0.5f && leaf.Scroll > 1, over > 0.5f && leaf.Scroll < over - 1);
        var side = gutter > 0 ? size.X - (gutter / 2) : size.X / 2;
        var (up, down) = (start + new Vector2(side, UI.Draw.Px(7)), start + new Vector2(side, size.Y - UI.Draw.Px(7)));
        if (leaf.Style == TabStyle.Icons)
        {
            // There is only just room for these, numbers included.
            var ((a, b), (c, d)) = (EdgeSpot(up, false, before.Count), EdgeSpot(down, true, after.Count));
            up.X -= ((a.X + b.X) / 2) - up.X;
            down.X -= ((c.X + d.X) / 2) - down.X;
        }

        using (new Clip(start - Vector2.One, size + new Vector2(2)))
        {
            var onArrow = less && Jump(leaf, up, false, before, size.Y);
            onArrow |= more && Jump(leaf, down, true, after, size.Y);
            foreach (var s in spots.Where(s => !s.Hidden))
                if (s.Conv.Length > 0)
                    Tab(
                        leaf,
                        s.Conv,
                        open,
                        s.At - new Vector2(0, moved),
                        new Vector2(s.Width, tall),
                        Names.Of(s.Conv),
                        true,
                        !onArrow,
                        true
                    );
                else
                    Folder(
                        leaf,
                        s.Folder!,
                        spots.Where(o => o.Folder == s.Folder && o.Conv.Length > 0).Select(o => o.Conv).ToList(),
                        open,
                        s.At - new Vector2(0, moved),
                        new Vector2(s.Width, tall),
                        !onArrow
                    );
        }

        if (less)
            Edge(up, false, before, true);
        if (more)
            Edge(down, true, after, true);
    }

    private void Folder(DockPart leaf, TabFolder folder, List<string> inside, string open, Vector2 local, Vector2 size, bool free)
    {
        var t = plugin.Theme;
        ImGui.SetCursorPos(local);
        var at = ImGui.GetCursorScreenPos();
        panels.Lies(folder.Key(), at, size);
        if (ImGui.InvisibleButton(folder.Key(), size) && free)
        {
            folder.Folded = !folder.Folded;
            plugin.SavePlaces();
        }

        var hover = ImGui.IsItemHovered() && free;
        plugin.Window.FolderOptions(folder);
        var (dl, faint, closed) = (ImGui.GetWindowDrawList(), ImGui.GetStyle().Alpha, folder.Folded);
        var flash = closed && inside.Exists(plugin.Flashes);
        var icon = leaf.Style == TabStyle.Icons;
        if (icon && hover)
            UI.Draw.Tip(ChatWindow.FolderTip(folder, inside));
        if (icon && !closed)
            // Holds its tabs together.
            dl.AddRectFilled(
                at,
                at + size + new Vector2(0, inside.Count * (size.Y + UI.Draw.Px(2))),
                Theme.Alpha(t.Ink, 0.07f * faint),
                UI.Draw.Px(8)
            );
        if (hover || panels.Into == folder || (closed && inside.Contains(open)))
            dl.AddRectFilled(
                at,
                at + size,
                panels.Into == folder ? Theme.Alpha(t.Accent, 0.4f) : Theme.Alpha(t.Raise, 0.8f),
                UI.Draw.Px(7)
            );
        if (flash)
            Theme.Soft(dl, at, at + size, Theme.Alpha(t.Lit(Theme.Pulse()), faint), UI.Draw.Px(7));
        if (icon)
        {
            ChatWindow.FolderFace(plugin, folder, at, size.Y, faint, flash);
            if (closed)
                ChatWindow.Badge(plugin, inside.Where(c => Counts(c, open)).Sum(plugin.Unseen), flash, at, size.X);
            return;
        }

        var ink = Theme.Alpha(flash ? t.On : t.Ink, faint);
        var middle = at.Y + (size.Y / 2);
        UI.Draw.Icon(
            folder.Icon != 0 ? (FontAwesomeIcon)folder.Icon
                : closed ? FontAwesomeIcon.Folder
                : FontAwesomeIcon.FolderOpen,
            new Vector2(at.X + UI.Draw.Px(14), middle),
            !flash && folder.Colour != 0 ? Theme.Alpha(folder.Colour, faint) : ink,
            UI.Draw.Px(11)
        );
        var n = closed ? Math.Min(99, inside.Where(c => Counts(c, open)).Sum(plugin.Unseen)) : 0;
        var number = UI.Draw.Size(n.ToString(), true);
        var box = new Vector2(Math.Max(number.Y + UI.Draw.Px(1), number.X + UI.Draw.Px(6)), number.Y + UI.Draw.Px(1));
        var room = size.X - UI.Draw.Px(32) - (n > 0 ? box.X : 0);
        UI.Draw.Text(new Vector2(at.X + UI.Draw.Px(26), UI.Draw.Top(middle)), ink, UI.Draw.Fit(folder.Name, Math.Max(1, room)));
        if (n > 0)
            UI.Draw.Count(
                at + new Vector2(size.X - box.X - UI.Draw.Px(3), (size.Y - box.Y) / 2),
                box,
                flash ? t.On : t.Accent,
                flash ? t.Accent : t.On,
                n.ToString()
            );
    }

    private void Tab(
        DockPart leaf,
        string conv,
        string open,
        Vector2 local,
        Vector2 size,
        string label,
        bool many,
        bool free,
        bool face = false
    )
    {
        var t = plugin.Theme;
        var (w, tall) = (size.X, size.Y);
        var pad = UI.Draw.Px(many ? 7 : 6);
        ImGui.SetCursorPos(local);
        var at = ImGui.GetCursorScreenPos();
        if (many || !leaf.IsBeside())
            panels.Lies(conv, at, size);
        ImGui.InvisibleButton("tab" + conv, size);
        var hover = ImGui.IsItemHovered() && free;
        if (ImGui.IsItemActivated())
        {
            leaf.Open = conv;
            if (Dock.Find(conv) is { } real)
                real.Open = conv;
            plugin.Unnoticed.Opened(conv);
            panels.Down(Dock, conv);
        }

        if (hover && ImGui.IsMouseReleased(ImGuiMouseButton.Middle))
            plugin.Window.ClosePop(conv);
        if (ImGui.IsItemDeactivated() && hover && panels.Moving.Length == 0)
        {
            if (Folded)
                Svc.Framework.RunOnTick(() => Fold(false));
            else if (conv == open)
                Type(conv);
        }

        Menu(conv);
        var dl = ImGui.GetWindowDrawList();
        var here = conv == open;
        if (many && (here || hover))
            dl.AddRectFilled(at, at + size, Theme.Alpha(t.Raise, here ? 1 : 0.6f), UI.Draw.Px(7));
        var title = !many && leaf.IsBeside();
        var flash = !title && plugin.Flashes(conv);
        var faint = ImGui.GetStyle().Alpha;
        if (flash)
            Theme.Soft(dl, at, at + size, Theme.Alpha(t.Lit(Theme.Pulse()), faint), UI.Draw.Px(7));
        if (many && leaf.Style == TabStyle.Icons)
        {
            if (hover)
                UI.Draw.Tip(plugin.Window.TabTip(conv));
            ChatWindow.Face(plugin, conv, at, tall, faint, flash);
            plugin.Window.OnlineMark(conv, at, tall, faint);
            if (!here && plugin.Unanswered(conv))
                ChatWindow.ReplyMark(plugin, at, tall, faint);
            if (Counts(conv, open))
                ChatWindow.Badge(plugin, conv, at, w);
            return;
        }

        var badge = title ? 0 : BadgeRoom(conv, open);
        var lead = pad + (face ? FaceRoom : 0);
        if (face)
            ChatWindow.Face(plugin, conv, at + new Vector2(UI.Draw.Px(3), 0), tall, faint, flash, true);
        var name = UI.Draw.Fit(label, Math.Max(1, w - lead - pad - badge));
        if (hover && plugin.Unanswered(conv))
            UI.Draw.Tip(Names.Full(conv) + "\nYou haven't answered yet");
        else if (hover && name != Names.Full(conv))
            UI.Draw.Tip(Names.Full(conv));
        UI.Draw.Text(
            new Vector2(at.X + lead, UI.Draw.Top(at.Y + (tall / 2))),
            flash ? Theme.Alpha(t.On, faint) : Theme.Alpha(t.Colour(Names.ColourOf(conv)), (here ? 1 : 0.75f) * faint),
            name
        );
        if (badge <= 0)
            return;
        if (!Counts(conv, open))
        {
            UI.Draw.Icon(FontAwesomeIcon.Reply, at + new Vector2(w - UI.Draw.Px(10), tall / 2), Theme.Alpha(t.Dim, faint), UI.Draw.Px(8));
            return;
        }

        var count = Count(conv);
        var number = UI.Draw.Size(count, true);
        var (h, bw) = (number.Y + UI.Draw.Px(1), Math.Max(number.Y + UI.Draw.Px(1), number.X + UI.Draw.Px(6)));
        var o = at + new Vector2(w - bw - UI.Draw.Px(3), (tall - h) / 2);
        UI.Draw.Count(o, new Vector2(bw, h), flash ? t.On : t.Accent, flash ? t.Accent : t.On, count);
    }

    // Goes to what waits out of view. Before the tabs under it, so that it gets the click.
    private bool Jump(DockPart leaf, Vector2 mid, bool on, OutOfView there, float view)
    {
        var (from, to) = EdgeSpot(mid, on, there.Count);
        ImGui.SetCursorScreenPos(from);
        var hit = ImGui.InvisibleButton(on ? "further" : "back", to - from);
        var hover = ImGui.IsItemHovered();
        if (hover)
            UI.Draw.Tip(there.Tip(on));
        if (!hit)
            return hover;
        if (there.Next(on) is not { } next)
        {
            leaf.Scroll += view * (on ? 0.8f : -0.8f);
            return hover;
        }

        leaf.Open = next;
        if (Dock.Find(next) is { } real)
            real.Open = next;
        plugin.Unnoticed.Opened(next);
        if (Folded)
            Svc.Framework.RunOnTick(() => Fold(false));
        return hover;
    }

    // Another tell in here, also one from long ago.
    private void Plus(string open, Vector2 at, float side)
    {
        var t = plugin.Theme;
        ImGui.SetCursorPos(at);
        if (UI.Draw.IconButton("plus", FontAwesomeIcon.Plus, "Open a tell", side, UI.Draw.Px(9), t.Dim, t.Raise, Fade))
        {
            tells.Ask();
            ImGui.OpenPopup("tells");
        }

        using var pad = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(8)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)));
        using var menu = ImRaii.Popup("tells");
        if (!menu)
            return;
        // Not now: the windows are being drawn.
        tells.Draw(tells.All(), conv => Svc.Framework.RunOnTick(() => panels.Add(Dock, open, conv)));
        Screens.KeepMenu();
    }

    private static (Vector2 From, Vector2 To) EdgeSpot(Vector2 mid, bool right, string count)
    {
        var round = UI.Draw.Px(8.5f);
        var more = count.Length > 0 ? UI.Draw.Size(count, true).X + UI.Draw.Px(3) : 0;
        return (mid - new Vector2(round + (right ? more : 0), round), mid + new Vector2(round + (right ? 0 : more), round));
    }

    private void Edge(Vector2 mid, bool right, OutOfView there, bool down = false)
    {
        var count = there.Count;
        var number = UI.Draw.Size(count, true);
        var round = UI.Draw.Px(8.5f);
        var (from, to) = EdgeSpot(mid, right, count);
        var ring = new Vector2(UI.Draw.Px(2));
        var (back, ink) = there.Colours(plugin.Theme);
        var dl = ImGui.GetWindowDrawList();
        // Keeps it apart from a tab of the same colour under it.
        dl.AddRectFilled(from - ring, to + ring, plugin.Theme.Side, round + ring.X);
        dl.AddRectFilled(from, to, back, round);
        var arrow = (down, right) switch
        {
            (true, true) => FontAwesomeIcon.ChevronDown,
            (true, false) => FontAwesomeIcon.ChevronUp,
            (_, true) => FontAwesomeIcon.ChevronRight,
            _ => FontAwesomeIcon.ChevronLeft,
        };
        UI.Draw.Icon(arrow, mid, ink, UI.Draw.Px(8));
        if (count.Length > 0)
            UI.Draw.Text(
                new Vector2(mid.X + (right ? -UI.Draw.Px(5) - number.X : UI.Draw.Px(5)), UI.Draw.Top(mid.Y, true)),
                ink,
                count,
                true
            );
    }

    private void Menu(string conv)
    {
        using var pad = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(8)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(4)));
        using var menu = ImRaii.ContextPopupItem("menu" + conv);
        if (!menu)
            return;
        UI.Draw.Words(Names.Of(conv), plugin.Theme.Dim);
        var part = ImGui.GetCursorPosY();
        if (Convs.IsTab(conv) && ImGui.Selectable("Edit this tab…"))
            plugin.Settings.EditTab(conv);
        plugin.Window.PinsMenu(conv);
        if (plugin.Unanswered(conv) && ImGui.Selectable("No answer needed"))
            plugin.NeedsNoAnswer(conv);
        plugin.Window.RemindMenu(conv);
        if (Dock.Find(conv)?.Style == TabStyle.Side)
            plugin.Window.FolderMenu(conv);

        UI.Draw.MenuLine(ref part);
        if (panels.All.GetValueOrDefault(conv) is { CanType: true } p && ImGui.Selectable(p.Typing ? "Hide text box" : "Show text box"))
            p.ToggleBox();
        WindowMenu(conv);

        UI.Draw.MenuLine(ref part);
        // Not now: the windows are being drawn.
        if ((!Dock.Alone() || Glued) && ImGui.Selectable("Move to its own window"))
            Svc.Framework.RunOnTick(() => panels.Separate(conv));
        if (ImGui.Selectable(Convs.IsSide(conv) ? "Back to the side tabs" : "Back to the main window"))
            plugin.Window.TogglePop(conv);
        if (Convs.IsTell(conv) && ImGui.Selectable("Close this tell"))
            plugin.Window.ClosePop(conv);
    }

    // What goes for all of its tabs.
    private void WindowMenu(string conv)
    {
        using var menu = ImRaii.Menu("This window");
        if (!menu)
            return;
        var solid = Solid * 100;
        ImGui.SetNextItemWidth(UI.Draw.Px(150));
        if (ImGui.SliderFloat("##opacity", ref solid, 0, 100, "Opacity %.0f%%", ImGuiSliderFlags.AlwaysClamp))
            Dock.Opacity = solid / 100;
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
        if (Dock.Opacity is not null && ImGui.Selectable("Same opacity as the rest"))
        {
            Dock.Opacity = null;
            plugin.Save();
        }

        if (!Joined && ImGui.Selectable(Dock.Fades ? "Keep it in sight" : "Fade out when quiet"))
        {
            Dock.Fades = !Dock.Fades;
            Stir();
            plugin.SavePlaces();
        }

        if (!Glued && !Joined && ImGui.Selectable(Dock.OnTop ? "Don't keep on top" : "Keep on top"))
        {
            Dock.OnTop = !Dock.OnTop;
            plugin.SavePlaces();
        }

        if (Dock.Find(conv) is not { } leaf || leaf.Tabs.Count < 2 || !leaf.Tabs.Exists(Convs.IsTell))
            return;
        using var how = ImRaii.Menu("Tell tabs");
        if (!how)
            return;
        foreach (var (style, name) in Styles)
            if (ImGui.MenuItem(name, "", plugin.Config.TellTabs == style))
            {
                plugin.Config.TellTabs = style;
                plugin.Save();
            }
    }

    private readonly ref struct Clip
    {
        public Clip(Vector2 at, Vector2 size) => ImGui.PushClipRect(at, at + size, true);

        public void Dispose() => ImGui.PopClipRect();
    }
}
