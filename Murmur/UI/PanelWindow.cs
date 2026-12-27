using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

public sealed class PanelWindow : Window
{
    private readonly Plugin plugin;
    private readonly Panels panels;
    private IDisposable? style;
    private (Vector2 At, Vector2 Size)? place;
    private bool placed,
        apart;
    private static uint classes = 0x4D750000;
    private readonly ImGuiWindowClass own = new() { ClassId = ++classes, DockingAllowUnclassed = 1 };

    public Dock Dock { get; }
    public Vector2 At { get; private set; }
    public Vector2 DrawnSize { get; private set; }
    public uint Key { get; private set; }
    public bool Joined { get; private set; }

    public PanelWindow(Plugin plugin, Panels panels, Dock dock, int others)
        : base($"Murmur###MurmurPop{dock.Id}")
    {
        (this.plugin, this.panels, Dock) = (plugin, panels, dock);
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
        Position =
            plugin.Window.At
            + new Vector2(plugin.Window.Width + 44 + (plugin.Side.Tab.Length > 0 ? plugin.Config.SideWidth : 0), 0)
            + new Vector2(28 * (others % 8));
        PositionCondition = ImGuiCond.FirstUseEver;
        Size = new Vector2(280, 220);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public void Place(Vector2 at, Vector2 size, bool keep = true)
    {
        var view = ImGui.GetMainViewport();
        var inside =
            at.X + size.X > view.Pos.X && at.Y + size.Y > view.Pos.Y && at.X < view.Pos.X + view.Size.X && at.Y < view.Pos.Y + view.Size.Y;
        size = Vector2.Min(size, view.Size);
        place = (inside && keep ? Vector2.Clamp(at, view.Pos, view.Pos + view.Size - size) : at, size);
    }

    public override bool DrawConditions() => plugin.Config.Shown && ChatWindow.GameReady && Docks.Shows(Dock.Root, panels.Visible);

    public override void PreDraw()
    {
        var c = plugin.Config;
        var moving = panels.Moving == Dock.Id;
        var ghost = moving && panels.Over is not null;
        BgAlpha = c.Opacity * (ghost ? 0.5f : 1);
        Flags =
            ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoFocusOnAppearing;
        if (c.Locked)
            Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
        WindowName = $"{Names.Of(Dock.Root.Leaves().First().Open)}###MurmurPop{Dock.Id}";
        // Every one has its own class, so ImGui docks it with ordinary windows but leaves joining each other to us.
        var mine = own;
        ImGui.SetNextWindowClass(ref mine);
        if (apart)
            ImGui.SetNextWindowDockID(0, ImGuiCond.Always);
        apart = false;
        var scale = Math.Max(0.1f, ImGuiHelpers.GlobalScale);
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = Docks.Least(Dock.Root, new Vector2(170, 120), 5),
            MaximumSize = new Vector2(3000, 2400),
        };

        // Through the window's own settings: Dalamud sets those last.
        if (place is { } p)
        {
            (Position, PositionCondition) = (p.At, ImGuiCond.Always);
            (Size, SizeCondition) = (p.Size / scale, ImGuiCond.Always);
            (place, placed) = (null, true);
        }
        else if (placed)
        {
            (Position, Size, placed) = (null, null, false);
        }

        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero).Push(ImGuiStyleVar.Alpha, ghost ? 0.6f : 1)
        );
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public override unsafe void Draw()
    {
        var me = ImGuiP.GetCurrentWindow();
        Key = me.ID;
        Joined = ImGui.IsWindowDocked();
        // From before panels joined by themselves: ImGui had put them together.
        if (Joined && !me.DockNode.IsNull)
            apart = OnlyPanels(me.DockNode);
        (At, DrawnSize) = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
        Docks.Layout(Dock.Root, At, DrawnSize, Panels.Gap, panels.Visible);
        var n = 0;
        foreach (var s in Dock.Root.Splits().ToList())
            if (Docks.Shows(s.A!, panels.Visible) && Docks.Shows(s.B!, panels.Visible))
                Divider(s, n++);
        n = 0;
        foreach (var leaf in Dock.Root.Leaves().ToList())
            if (leaf.Tabs.Exists(panels.Visible))
                DrawLeaf(leaf, n++);

        if (panels.Pick is { } pick && pick.Dock == Dock.Id)
        {
            panels.Pick = null;
            ImGuiP.StartMouseMovingWindow(me);
            if (pick.At is { } hold)
                ImGui.GetCurrentContext().ActiveIdClickOffset = hold;
        }

        if (panels.Over is { } o && o.Dock == Dock.Id)
            Mark(o.Leaf, o.Side);
    }

    private static unsafe bool OnlyPanels(ImGuiDockNodePtr node)
    {
        if (node.Windows.Size < 2)
            return false;
        for (var i = 0; i < node.Windows.Size; i++)
            if (
                !System
                    .Text.Encoding.UTF8.GetString(
                        System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(node.Windows[i].Handle->Name)
                    )
                    .Contains("###MurmurPop")
            )
                return false;
        return true;
    }

    private void Divider(DockPart s, int n)
    {
        var gap = Panels.Gap;
        var room = Math.Max(2, (s.Down ? s.Size.Y : s.Size.X) - gap);
        var first = MathF.Round(room * Math.Clamp(s.Share, 0.05f, 0.95f));
        var at = s.At + (s.Down ? new Vector2(0, first) : new Vector2(first, 0));
        var size = s.Down ? new Vector2(s.Size.X, gap) : new Vector2(gap, s.Size.Y);
        var lit = false;
        if (!plugin.Config.Locked)
        {
            ImGui.SetCursorScreenPos(at);
            ImGui.InvisibleButton("divider" + n, Vector2.Max(size, Vector2.One));
            lit = ImGui.IsItemHovered() || ImGui.IsItemActive();
            if (lit)
                ImGui.SetMouseCursor(s.Down ? ImGuiMouseCursor.ResizeNs : ImGuiMouseCursor.ResizeEw);
            if (ImGui.IsItemActive())
            {
                var one = new Vector2(UI.Draw.Px(120), UI.Draw.Px(90));
                var (a, b) = (Docks.Least(s.A!, one, gap), Docks.Least(s.B!, one, gap));
                var (low, high) = s.Down ? (a.Y, room - b.Y) : (a.X, room - b.X);
                var to = s.Down ? ImGui.GetMousePos().Y - s.At.Y : ImGui.GetMousePos().X - s.At.X;
                if (high > low)
                    s.Share = Math.Clamp(to - (gap / 2), low, high) / room;
            }

            if (ImGui.IsItemDeactivated())
                plugin.Save();
        }

        var (mid, thin) = (at + (size / 2), Math.Max(1, UI.Draw.Px(lit ? 2 : 1)));
        var half = s.Down ? new Vector2((size.X / 2) - UI.Draw.Px(6), thin / 2) : new Vector2(thin / 2, (size.Y / 2) - UI.Draw.Px(6));
        ImGui
            .GetWindowDrawList()
            .AddRectFilled(mid - half, mid + half, lit ? plugin.Theme.Accent : Theme.Alpha(plugin.Theme.Ink, 0.14f), thin / 2);
    }

    private void DrawLeaf(DockPart leaf, int n)
    {
        var tabs = leaf.Tabs.Where(panels.Visible).ToList();
        var open = tabs.Contains(leaf.Open) ? leaf.Open : tabs[0];
        ImGui.SetCursorScreenPos(leaf.At);
        using var child = ImRaii.Child(
            "part" + n,
            Vector2.Max(leaf.Size, Vector2.One),
            false,
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
        );
        if (!child)
            return;
        var t = plugin.Theme;
        var side = UI.Draw.Px(20);
        var x = leaf.Size.X - side - UI.Draw.Px(5);
        ImGui.SetCursorPos(new Vector2(x, UI.Draw.Px(3)));
        if (UI.Draw.IconButton("close", FontAwesomeIcon.Times, "Close", side, UI.Draw.Px(12), t.Dim, t.Raise))
            plugin.Window.TogglePop(open);
        Tabs(leaf, tabs, open, x - UI.Draw.Px(8), side);
        using var id = ImRaii.PushId(open);
        panels.All[open].Draw(leaf.Size, Panels.Head);
    }

    private void Tabs(DockPart leaf, List<string> tabs, string open, float room, float tall)
    {
        var t = plugin.Theme;
        var gap = UI.Draw.Px(3);
        var pad = UI.Draw.Px(tabs.Count > 1 ? 7 : 6);
        var x = UI.Draw.Px(4);
        float Badge(string c) => c != open && plugin.Store.Unread(c) > 0 ? UI.Draw.Size(Count(c), true).X + UI.Draw.Px(10) : 0;
        room -= gap * (tabs.Count - 1);
        var brief = tabs.Count > 1 && tabs.Sum(c => UI.Draw.Size(Names.Of(c)).X + (pad * 2) + Badge(c)) > room;
        string Label(string c) => brief && Convs.IsTell(c) && !Names.Mask.On ? Names.Of(c).Split(' ')[0] : Names.Of(c);
        var wants = tabs.ConvertAll(c => UI.Draw.Size(Label(c)).X + (pad * 2) + Badge(c));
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
        ImGui.PushClipRect(start, start + new Vector2(view, tall), true);
        var (before, after) = (false, false);
        for (var i = 0; i < tabs.Count; i++)
        {
            var conv = tabs[i];
            var w = widths[i];
            if (plugin.Store.Unread(conv) > 0 && conv != open)
            {
                before |= ImGui.GetWindowPos().X + x + (w / 2) < start.X;
                after |= ImGui.GetWindowPos().X + x + (w / 2) > start.X + view;
            }

            ImGui.SetCursorPos(new Vector2(x, UI.Draw.Px(3)));
            var at = ImGui.GetCursorScreenPos();
            panels.Middle(conv, at.X + (w / 2));
            ImGui.InvisibleButton("tab" + conv, new Vector2(w, tall));
            var hover = ImGui.IsItemHovered();
            if (ImGui.IsItemActivated())
            {
                leaf.Open = conv;
                panels.Down(Dock, conv);
            }

            if (hover && ImGui.IsMouseReleased(ImGuiMouseButton.Middle))
                plugin.Window.TogglePop(conv);
            if (ImGui.IsItemDeactivated() && hover && panels.Moving.Length == 0 && conv == open)
                Type(conv);
            Menu(conv);
            var dl = ImGui.GetWindowDrawList();
            var here = conv == open;
            if (tabs.Count > 1 && (here || hover))
                dl.AddRectFilled(at, at + new Vector2(w, tall), Theme.Alpha(t.Raise, here ? 1 : 0.6f), UI.Draw.Px(7));
            if (plugin.Flashes(conv) && !here)
                dl.AddRectFilled(
                    at,
                    at + new Vector2(w, tall),
                    Theme.Alpha(t.Accent, (0.1f + (0.45f * Theme.Pulse())) * ImGui.GetStyle().Alpha),
                    UI.Draw.Px(7)
                );
            var badge = Badge(conv);
            var name = UI.Draw.Fit(Label(conv), Math.Max(1, w - (pad * 2) - badge));
            if (hover && name != Names.Of(conv))
                UI.Draw.Tip(Names.Of(conv));
            UI.Draw.Text(
                at + new Vector2(pad, (tall - ImGui.GetTextLineHeight()) / 2),
                Theme.Alpha(t.Colour(Names.ColourOf(conv)), (here ? 1 : 0.75f) * ImGui.GetStyle().Alpha),
                name
            );
            if (badge > 0)
            {
                var s = Count(conv);
                var size = UI.Draw.Size(s, true);
                var (h, bw) = (size.Y + UI.Draw.Px(1), Math.Max(size.Y + UI.Draw.Px(1), size.X + UI.Draw.Px(6)));
                var o = at + new Vector2(w - bw - UI.Draw.Px(3), (tall - h) / 2);
                dl.AddRectFilled(o, o + new Vector2(bw, h), t.Accent, h / 2);
                UI.Draw.Text(o + ((new Vector2(bw, h) - size) / 2), t.On, s, true);
            }

            x += w + gap;
        }

        ImGui.PopClipRect();
        if (over <= 0.5f)
            return;
        if (leaf.Scroll > 1)
            Edge(start + new Vector2(UI.Draw.Px(6), tall / 2), FontAwesomeIcon.ChevronLeft, before);
        if (leaf.Scroll < over - 1)
            Edge(start + new Vector2(view - UI.Draw.Px(6), tall / 2), FontAwesomeIcon.ChevronRight, after);
    }

    private void Edge(Vector2 mid, FontAwesomeIcon icon, bool unread)
    {
        var t = plugin.Theme;
        ImGui.GetWindowDrawList().AddCircleFilled(mid, UI.Draw.Px(8.5f), unread ? t.Accent : t.Side);
        UI.Draw.Icon(icon, mid, unread ? t.On : t.Ink, UI.Draw.Px(8));
    }

    private string Count(string conv) => Math.Min(99, plugin.Store.Unread(conv)).ToString();

    private void Type(string conv)
    {
        if (panels.All[conv] is { Typing: true } p)
            p.Input.Focus();
        else if (Names.ReplyTarget(conv) is { } target)
            plugin.Window.Focus(target, "");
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
        // Not now: the windows are being drawn.
        if (!Dock.Alone() && ImGui.Selectable("Move to its own window"))
            Svc.Framework.RunOnTick(() => panels.Separate(conv));
        if (Convs.IsTab(conv) && ImGui.Selectable("Edit this tab…"))
            plugin.Settings.EditTab(conv);
        if (ImGui.Selectable("Back to the main window"))
            plugin.Window.TogglePop(conv);
    }

    private void Mark(DockPart leaf, DockSide side)
    {
        var t = plugin.Theme;
        var dl = ImGui.GetForegroundDrawList(ImGui.GetWindowViewport());
        var part = leaf.Size * 0.42f;
        var (from, to) = (leaf.At, leaf.At + leaf.Size);
        if (side == DockSide.Left)
            to.X = from.X + part.X;
        else if (side == DockSide.Right)
            from.X = to.X - part.X;
        else if (side == DockSide.Above)
            to.Y = from.Y + part.Y;
        else if (side == DockSide.Below)
            from.Y = to.Y - part.Y;
        var in3 = new Vector2(UI.Draw.Px(3));
        dl.AddRectFilled(from + in3, to - in3, Theme.Alpha(t.Accent, 0.32f), UI.Draw.Px(9));
        dl.AddRect(from + in3, to - in3, t.Accent, UI.Draw.Px(9), ImDrawFlags.None, Math.Max(1, UI.Draw.Px(1.5f)));
        var icon = side switch
        {
            DockSide.Left => FontAwesomeIcon.ArrowLeft,
            DockSide.Right => FontAwesomeIcon.ArrowRight,
            DockSide.Above => FontAwesomeIcon.ArrowUp,
            DockSide.Below => FontAwesomeIcon.ArrowDown,
            _ => FontAwesomeIcon.Clone,
        };
        var mid = (from + to) / 2;
        dl.AddCircleFilled(mid, UI.Draw.Px(15), t.Accent);
        UI.Draw.Icon(icon, mid, t.On, UI.Draw.Px(14), dl);
    }
}
