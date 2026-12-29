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
    private readonly DockPart strip = new();
    private readonly Shrinker shrink;
    private readonly TellPicker tells;
    private IDisposable? style;
    private (Vector2 At, Vector2? Size)? place;
    private bool placed,
        apart;
    private static uint classes = 0x4D750000;
    private readonly ImGuiWindowClass own = new() { ClassId = ++classes, DockingAllowUnclassed = 1 };

    public Dock Dock { get; }
    public Vector2 At { get; private set; }
    public Vector2 DrawnSize { get; private set; }
    public uint Key { get; private set; }
    public bool Joined { get; private set; }
    public bool Glued => Dock.Beside != DockSide.Middle;
    public bool Fixed => Joined || Glued;
    private float Solid => Dock.Opacity ?? plugin.Config.Opacity;

    // The other plugin's window it is docked with decides the size, so there is nothing to fold then.
    private bool Folded => Dock.Folded && !Joined;
    private bool Slim => Folded && Dock.Beside is DockSide.Left or DockSide.Right;
    private DateTime stirred = DateTime.Now;
    private (Vector2 At, float Side) through;

    private bool LetsThrough => Dock.ClickThrough && !Joined && !Folded && !Dock.Small;

    // 1 is there, 0 is faded out.
    public float Shown { get; private set; } = 1;
    public bool Gone => Shown <= 0;
    private float Fade => Glued ? plugin.Window.Fade : 1;
    private readonly int others;
    private bool started;

    public PanelWindow(Plugin plugin, Panels panels, Dock dock, int others)
        : base($"Murmur###MurmurPop{dock.Id}")
    {
        (this.plugin, this.panels, Dock) = (plugin, panels, dock);
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
        this.others = others;
        shrink = new Shrinker(plugin);
        tells = new TellPicker(plugin);
    }

    // Beside the chat and its side tabs, one next to the other for as long as there is room.
    private void FirstPlace()
    {
        var pins = Dock.Find(Convs.Pinned) is not null;
        (Size, SizeCondition) = (pins ? UI.Draw.WindowSize(380, 90) : UI.Draw.WindowSize(280, 220), ImGuiCond.FirstUseEver);
        var (chat, side) = (plugin.Window, plugin.Side);
        var whole = chat.Whole;
        var view = Screens.Of(whole.At, whole.Size);
        var size = Size.Value * ImGuiHelpers.GlobalScale;
        var step = size.X + UI.Draw.Px(8);
        var beside = UI.Draw.Px(35 + (side.Tab.Length > 0 ? plugin.Config.SideWidth : 0));
        var from = side.OnLeft ? whole.At.X - beside - size.X : whole.At.X + whole.Size.X + beside;
        var room = side.OnLeft ? from - view.Pos.X : view.Pos.X + view.Size.X - from - size.X;
        var fits = Math.Max(1, 1 + (int)(room / step));
        var at = new Vector2(from + (others % fits * step * (side.OnLeft ? -1 : 1)), chat.At.Y - (others / fits * UI.Draw.Px(28)));
        Position = Vector2.Clamp(at, view.Pos, Vector2.Max(view.Pos, view.Pos + view.Size - size));
        PositionCondition = ImGuiCond.FirstUseEver;
    }

    public void Place(Vector2 at, Vector2 size, bool keep = true)
    {
        size = Vector2.Min(size, Screens.Of(at, size).Size);
        place = (keep ? Screens.Keep(at, size) : at, size);
    }

    // To the mouse, as big as it was the last time.
    public void Carry(Vector2 at) => place = (at, place?.Size);

    // Back beside the chat. Gives the size it takes up there.
    public Vector2 PutBack(Vector2 at)
    {
        if (Fixed)
            return Vector2.Zero;
        (Dock.BubbleAt, Dock.FullAt) = (null, null);
        var size =
            Dock.Small ? Bubble.Room
            : DrawnSize.X >= 1 ? Vector2.Min(DrawnSize, ImGui.GetMainViewport().Size)
            : UI.Draw.WindowSize(280, 220) * ImGuiHelpers.GlobalScale;
        started = true;
        Place(at, size);
        return size;
    }

    public void Fold(bool on)
    {
        if (Dock.Folded == on)
            return;
        Dock.Folded = on;
        if (DrawnSize.X >= 1 && !Fixed)
        {
            if (on)
                Dock.Tall = DrawnSize.Y;
            Place(At, new Vector2(DrawnSize.X, on ? Panels.Head : Math.Max(Dock.Tall, UI.Draw.Px(120))));
        }
        plugin.Save();
    }

    public void Stir() => stirred = DateTime.Now;

    // Whether it can be seen, for one that goes away while nothing happens in it.
    public unsafe void Tick()
    {
        var c = plugin.Config;
        if (!Dock.Fades || Folded || Dock.Small || Joined)
        {
            Shown = 1;
            return;
        }

        if (!Up)
            return;
        if (Glued)
            (At, DrawnSize) = Spot();
        var g = ImGui.GetCurrentContext();
        var mouse = ImGui.GetMousePos();
        var over =
            mouse.X >= At.X
            && mouse.Y >= At.Y
            && mouse.X < At.X + DrawnSize.X
            && mouse.Y < At.Y + DrawnSize.Y
            && (g.HoveredWindow.IsNull || g.HoveredWindow.RootWindow.ID == Key);
        // Turning the camera across it is not looking for it.
        if (over && Gone && (ImGui.IsMouseDown(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right)))
            over = false;
        if (over || panels.Moving.Length > 0 || Busy())
            Stir();
        var quiet = (DateTime.Now - stirred).TotalSeconds > c.PopoutFade;
        Shown = Math.Clamp(Shown + (ImGui.GetIO().DeltaTime * (quiet ? -1.7f : 7)), 0, 1);
    }

    private bool Busy()
    {
        if (!Gone && ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel))
            return true;
        foreach (var conv in Dock.Tabs())
            if (
                plugin.Waits(conv)
                || (panels.All.GetValueOrDefault(conv) is { } p && (p.Input.Active || p.Input.Wanted || p.Input.HasText || p.Search.On))
            )
                return true;
        return false;
    }

    public void Minimise()
    {
        if (Glued)
        {
            Fold(true);
            return;
        }

        if (Dock.Small || Fixed || shrink.Leaving)
            return;
        (Dock.Wide, Dock.Tall) = (DrawnSize.X, DrawnSize.Y);
        if (!shrink.Leave())
            ToBubble();
    }

    private void ToBubble()
    {
        Dock.Small = true;
        Dock.FullAt = At;
        Place(Dock.BubbleAt ?? At, Bubble.Room);
        plugin.Save();
    }

    public void Restore()
    {
        shrink.Grow(Dock.Small);
        if (!Dock.Small)
            return;
        Dock.Small = false;
        // Dragged since it was put there: from now on the bubble has its own place.
        if (DrawnSize.X <= Bubble.Room.X + 1 && Vector2.Distance(At, Dock.BubbleAt ?? Dock.FullAt ?? At) > 1)
            Dock.BubbleAt = At;
        Place(Dock.FullAt ?? At, Full);
        plugin.Save();
    }

    private Vector2 Full => new(Math.Max(Dock.Wide, UI.Draw.Px(170)), Math.Max(Dock.Tall, UI.Draw.Px(120)));

    // Faded out it isn't drawn at all, so nothing invisible is left in the way.
    public override bool DrawConditions() => Up && !Gone;

    // Would be there, if it hadn't faded out.
    public bool OnTop => Dock.OnTop && !Glued;

    public bool Up =>
        plugin.Config.Shown && ChatWindow.GameReady && Docks.Shows(Dock.Root, panels.Visible) && !(Glued && plugin.Window.Away);

    // As wide or tall as the player made it, if the screen has the room.
    public float Thick
    {
        get
        {
            var flat = Dock.Beside is DockSide.Left or DockSide.Right;
            if (Folded)
                return flat ? UI.Draw.Px(36) : Panels.Head;
            var least = Docks.Least(Dock.Root, new Vector2(UI.Draw.Px(120), UI.Draw.Px(90)), Panels.Gap);
            var view = Screens.Of(plugin.Window.At, new Vector2(plugin.Window.Width, plugin.Window.Height)).Size * 0.7f;
            return Math.Max(flat ? least.X : least.Y, Math.Min(Dock.Thick, flat ? view.X : view.Y));
        }
    }

    private (Vector2 At, Vector2 Size) Spot()
    {
        var chat = plugin.Window;
        var (wide, tall, thick) = (chat.Width, chat.Height, Thick);
        return Dock.Beside switch
        {
            DockSide.Left => (chat.At - new Vector2(thick, 0), new Vector2(thick, tall)),
            DockSide.Right => (chat.At + new Vector2(wide, 0), new Vector2(thick, tall)),
            DockSide.Above => (chat.At - new Vector2(0, thick), new Vector2(wide, thick)),
            _ => (chat.At + new Vector2(0, tall), new Vector2(wide, thick)),
        };
    }

    public override void PreDraw()
    {
        var c = plugin.Config;
        var moving = panels.Moving == Dock.Id;
        var ghost = moving && (panels.Over is not null || panels.OverMain is not null);
        BgAlpha = Solid * (ghost ? 0.5f : 1);
        // Dalamud only uses this for one that is outside the game, where it is a window of its own to Windows.
        IsTopMost = OnTop;
        Flags =
            ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoFocusOnAppearing;
        if (Dock.Locked)
            Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize;
        if (Folded || Dock.Small)
            Flags |= ImGuiWindowFlags.NoResize;
        if (Glued)
            Flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoDocking;
        if (Dock.Small)
            Flags |= ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoDocking;
        if (shrink.Leaving)
            Flags |= ImGuiWindowFlags.NoInputs;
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
            MinimumSize = Docks.Least(Dock.Root, UI.Draw.WindowSize(170, 120), UI.Draw.WindowSize(5, 0).X),
            MaximumSize = new Vector2(3000, 2400),
        };
        if (Folded)
            SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(UI.Draw.WindowSize(120, 0).X, Panels.Head / scale),
                MaximumSize = new Vector2(3000, Panels.Head / scale),
            };
        if (Dock.Small)
            SizeConstraints = new WindowSizeConstraints { MinimumSize = Bubble.Room / scale, MaximumSize = Bubble.Room / scale };

        if (Glued)
        {
            SizeConstraints = null;
            place = Spot();
        }

        if (!started)
            FirstPlace();
        started = true;
        // Through the window's own settings: Dalamud sets those last.
        if (place is { } p)
        {
            (Position, PositionCondition) = (p.At, ImGuiCond.Always);
            if (p.Size is { } size)
                (Size, SizeCondition) = (size / scale, ImGuiCond.Always);
            (place, placed) = (null, true);
        }
        else if (placed)
        {
            (Position, Size, placed) = (null, null, false);
        }

        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii
                .PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
                .Push(ImGuiStyleVar.Alpha, ghost ? 0.6f : 1)
                .Push(ImGuiStyleVar.WindowMinSize, Vector2.One)
        );
    }

    public override void PostDraw()
    {
        if (shrink.Step(WindowName, (Dock.BubbleAt ?? At) + new Vector2(UI.Draw.Px(17), UI.Draw.Px(25))))
            ToBubble();
        if (Shown is > 0 and < 1)
            Shrinker.Fade(WindowName, Shown);
        if (LetsThrough)
        {
            ClickThrough.Apply(WindowName, through.At, through.Side);
            if (Glued && ClickThrough.Hovers(At, DrawnSize))
                plugin.Window.Wake();
        }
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
        if (Glued)
            Backing();
        // Folded, the parts keep the places they would have, for when one is dragged out.
        var folded = Folded;
        Docks.Layout(
            Dock.Root,
            At
                + (
                    Dock.Beside switch
                    {
                        DockSide.Left => new Vector2(Panels.Gap, 0),
                        DockSide.Above => new Vector2(0, Panels.Gap),
                        _ => Vector2.Zero,
                    }
                ),
            Dock.Small ? Full
                : folded && Slim ? new Vector2(Math.Max(Dock.Thick, UI.Draw.Px(120)), DrawnSize.Y)
                : folded && Glued ? new Vector2(DrawnSize.X, Math.Max(Dock.Thick, UI.Draw.Px(90)))
                : folded ? new Vector2(DrawnSize.X, Full.Y)
                : DrawnSize
                    - (
                        Dock.Beside switch
                        {
                            DockSide.Left or DockSide.Right => new Vector2(Panels.Gap, 0),
                            DockSide.Above or DockSide.Below => new Vector2(0, Panels.Gap),
                            _ => Vector2.Zero,
                        }
                    ),
            Panels.Gap,
            panels.Visible
        );
        if (Dock.Small)
            Minimised();
        else if (Slim)
            Column();
        else if (folded)
            Strip();
        else
            Parts();

        if (panels.Pick is { } pick && pick.Dock == Dock.Id)
        {
            panels.Pick = null;
            ImGuiP.StartMouseMovingWindow(me);
            if (pick.At is { } hold)
                ImGui.GetCurrentContext().ActiveIdClickOffset = hold;
        }

        if (panels.Over is { } o && o.Dock == Dock.Id)
            if (folded)
                Mark(plugin, At, DrawnSize, o.Side);
            else
                Mark(plugin, o.Leaf.At, o.Leaf.Size, o.Side);
    }

    // One with the chat: the corners between them are straight, and the edge on the far side changes the size.
    private void Backing()
    {
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))
            plugin.Window.Wake();
        var t = plugin.Theme;
        var side = Dock.Beside;
        var dl = ImGui.GetWindowDrawList();
        var (from, to) = (At, At + DrawnSize);
        dl.AddRectFilled(from, to, Theme.Alpha(t.Bg, Solid * Fade), UI.Draw.Px(12), plugin.Window.Corners(side));
        var line = Theme.Alpha(t.Ink, 0.14f * Fade);
        var inset = UI.Draw.Px(6);
        if (side is DockSide.Left or DockSide.Right)
        {
            var x = side == DockSide.Left ? to.X - 1 : from.X;
            dl.AddRectFilled(new Vector2(x, from.Y + inset), new Vector2(x + 1, to.Y - inset), line);
        }
        else
        {
            var y = side == DockSide.Above ? to.Y - 1 : from.Y;
            dl.AddRectFilled(new Vector2(from.X + inset, y), new Vector2(to.X - inset, y + 1), line);
        }

        if (Dock.Locked || Folded)
            return;
        var flat = side is DockSide.Left or DockSide.Right;
        var gap = Panels.Gap;
        var at = side switch
        {
            DockSide.Right => new Vector2(to.X - gap, from.Y),
            DockSide.Below => new Vector2(from.X, to.Y - gap),
            _ => from,
        };
        var size = flat ? new Vector2(gap, DrawnSize.Y) : new Vector2(DrawnSize.X, gap);
        ImGui.SetCursorScreenPos(at);
        ImGui.InvisibleButton("edge", Vector2.Max(size, Vector2.One));
        if (ImGui.IsItemActive())
        {
            var mouse = ImGui.GetMousePos();
            Dock.Thick = side switch
            {
                DockSide.Left => to.X - mouse.X,
                DockSide.Right => mouse.X - from.X,
                DockSide.Above => to.Y - mouse.Y,
                _ => mouse.Y - from.Y,
            };
        }

        if (ImGui.IsItemDeactivated())
        {
            Dock.Thick = Thick;
            plugin.Save();
        }

        if (!ImGui.IsItemHovered() && !ImGui.IsItemActive())
            return;
        ImGui.SetMouseCursor(flat ? ImGuiMouseCursor.ResizeEw : ImGuiMouseCursor.ResizeNs);
        var (mid, thin) = (at + (size / 2), UI.Draw.Px(1));
        var half = flat ? new Vector2(thin, (size.Y / 2) - UI.Draw.Px(12)) : new Vector2((size.X / 2) - UI.Draw.Px(12), thin);
        dl.AddRectFilled(mid - half, mid + half, t.Accent, thin);
    }

    private void Minimised()
    {
        var tabs = Dock.Tabs().Where(panels.Visible).ToList();
        var open = Dock.Root.Leaves().Select(l => l.Open).FirstOrDefault(tabs.Contains) ?? tabs[0];
        var names = string.Join(
            '\n',
            tabs.OrderBy(c => c == open ? 0 : 1).Select(c => Names.Of(c) + (plugin.Unseen(c) is > 0 and var n ? $", {n} unread" : ""))
        );
        var flash = tabs.Exists(plugin.Flashes);
        var many = Convs.IsTell(open) && tabs.Count(Convs.IsTell) > 1;
        if (Bubble.Button(plugin, tabs.Sum(plugin.Store.Unread), flash, many || !Convs.IsTell(open), names, (at, side, alpha) =>
            {
                if (many)
                    UI.Draw.Icon(
                        FontAwesomeIcon.Comments,
                        at + new Vector2(side / 2),
                        Theme.Alpha(flash ? plugin.Theme.On : plugin.Theme.Colour(open), alpha),
                        UI.Draw.Px(15)
                    );
                else
                    ChatWindow.Face(plugin, open, at, side, alpha, flash);
            }))
            Svc.Framework.RunOnTick(Restore);
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left) && !Dock.Locked)
            panels.Pick = (Dock.Id, null);
        Menu(open);
    }

    private void Parts()
    {
        var n = 0;
        foreach (var s in Dock.Root.Splits().ToList())
            if (Docks.Shows(s.A!, panels.Visible) && Docks.Shows(s.B!, panels.Visible))
                Divider(s, n++);
        n = 0;
        var shown = Dock.Root.Leaves().Where(l => l.Tabs.Exists(panels.Visible)).ToList();
        var corner = shown.OrderBy(l => l.At.Y).ThenByDescending(l => l.At.X).FirstOrDefault();
        foreach (var leaf in shown)
            DrawLeaf(leaf, n++, leaf == corner && !Joined);
    }

    // Minimised at the side of the chat: its tabs, like the ones of the chat.
    private void Column()
    {
        var t = plugin.Theme;
        var side = UI.Draw.Px(28);
        ImGui.SetCursorScreenPos(At);
        using var alpha = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        using var child = ImRaii.Child("column", DrawnSize, false, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar);
        if (!child)
            return;
        var x = (DrawnSize.X - side) / 2;
        ImGui.SetCursorPos(new Vector2(x, UI.Draw.Px(4)));
        var arrow = Dock.Beside == DockSide.Left ? FontAwesomeIcon.ChevronLeft : FontAwesomeIcon.ChevronRight;
        if (UI.Draw.IconButton("expand", arrow, "Expand", side, UI.Draw.Px(10), t.Dim, t.Raise, Fade))
            Svc.Framework.RunOnTick(() => Fold(false));
        foreach (var conv in Dock.Tabs().Where(panels.Visible).ToList())
        {
            ImGui.SetCursorPosX(x);
            var at = ImGui.GetCursorScreenPos();
            var hit = ImGui.InvisibleButton("face" + conv, new Vector2(side));
            if (ImGui.IsItemActivated())
                panels.Down(Dock, conv);
            var hover = ImGui.IsItemHovered();
            if (hover)
                UI.Draw.Tip(Names.Of(conv) + (plugin.Unseen(conv) is > 0 and var n ? $"\n{n} unread" : ""));
            if (hit)
            {
                Dock.Find(conv)!.Open = conv;
                plugin.Unnoticed.Opened(conv);
                Svc.Framework.RunOnTick(() => Fold(false));
            }

            Menu(conv);
            var dl = ImGui.GetWindowDrawList();
            if (hover)
                dl.AddRectFilled(at, at + new Vector2(side), Theme.Alpha(t.Raise, 0.6f), UI.Draw.Px(8));
            if (plugin.Flashes(conv))
                Theme.Soft(dl, at, at + new Vector2(side), t.Blink(!Convs.IsTell(conv)), UI.Draw.Px(8));
            ChatWindow.Face(plugin, conv, at, side, Fade, plugin.Flashes(conv));
            ChatWindow.Badge(plugin, conv, at, side);
            if (plugin.Unanswered(conv))
                ChatWindow.ReplyMark(plugin, at, side, Fade);
        }
    }

    private void Strip()
    {
        var shown = Dock.Root.Leaves().Where(l => l.Tabs.Exists(panels.Visible)).ToList();
        if (shown.Count == 0)
            return;
        var row = shown[0];
        if (shown.Count > 1)
        {
            row = strip;
            row.Tabs = shown.SelectMany(l => l.Tabs).ToList();
            if (!row.Tabs.Contains(row.Open))
                row.Open = shown[0].Open;
        }

        var tabs = row.Tabs.Where(panels.Visible).ToList();
        ImGui.SetCursorScreenPos(At);
        using var child = ImRaii.Child(
            "strip",
            new Vector2(DrawnSize.X, Panels.Head),
            false,
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
        );
        if (child)
            Top(row, tabs, tabs.Contains(row.Open) ? row.Open : tabs[0], DrawnSize.X, true);
    }

    private void Top(DockPart leaf, List<string> tabs, string open, float width, bool fold)
    {
        var t = plugin.Theme;
        var side = UI.Draw.Px(20);
        var x = width - side - UI.Draw.Px(5);
        ImGui.SetCursorPos(new Vector2(x, UI.Draw.Px(3)));
        if (!LetsThrough && UI.Draw.IconButton("close", FontAwesomeIcon.Times, "Close", side, UI.Draw.Px(12), t.Dim, t.Raise, Fade))
            plugin.Window.ClosePop(open);
        if (Folded)
        {
            x -= side;
            ImGui.SetCursorPos(new Vector2(x, UI.Draw.Px(3)));
            // Not now: the size would change halfway through drawing.
            if (UI.Draw.IconButton("fold", FontAwesomeIcon.ChevronDown, "Expand", side, UI.Draw.Px(10), t.Dim, t.Raise))
                Svc.Framework.RunOnTick(() => Fold(false));
            Tabs(leaf, tabs, open, x - UI.Draw.Px(8), side);
            return;
        }

        var p = panels.All[open];
        using (ImRaii.PushId(open))
            x = p.Row.Draw(
                Tools(p, fold).ToList(),
                Vector2.Zero,
                x + UI.Draw.Px(3),
                Panels.Head,
                side,
                Fade,
                !p.Search.On && !LetsThrough,
                ref plugin.Config.PopToolsFolded
            );
        if (fold)
            through = p.Row.Through;
        if (!p.Search.On)
        {
            Tabs(leaf, tabs, open, x - UI.Draw.Px(8), side);
            return;
        }

        ImGui.SetCursorPos(new Vector2(UI.Draw.Px(10), UI.Draw.Top(Panels.Head / 2)));
        p.Search.DrawTitle(x - UI.Draw.Px(16), "Search this chat", Fade);
    }

    private IEnumerable<Tool> Tools(Panel p, bool corner)
    {
        if (LetsThrough)
        {
            if (corner)
                yield return p.Row.ClickThrough(Dock);
            yield break;
        }

        yield return p.Search.Button;
        if (p.Search.Finding)
        {
            yield return p.Search.More;
            yield break;
        }

        if (corner)
            yield return new("hide", FontAwesomeIcon.Minus, "Minimise", () => Svc.Framework.RunOnTick(Minimise));
        if (!Convs.IsTell(p.Conv) && p.Conv is not (Convs.Log or Convs.Battle))
            yield return new("only", FontAwesomeIcon.Filter, "Show only one player", () => plugin.Window.AskWho(p.Search))
            {
                Lit = p.Search.Only is not null,
                Colour = p.Search.Only is null ? plugin.Theme.Dim : plugin.Theme.Accent,
            };
        if (p.Search.Only is not null)
            yield break;
        if (corner && !Glued)
            yield return new("fold", FontAwesomeIcon.ChevronUp, "Collapse to the tabs", () => Svc.Framework.RunOnTick(() => Fold(true)))
            {
                Px = 10,
            };
        foreach (var o in p.Row.Shared(p.Conv, p.Input, () => plugin.Logs.OpenLogs(p.Conv), Dock))
            yield return o;
        if (corner && !Joined)
            yield return p.Row.ClickThrough(Dock);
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
        if (!Dock.Locked)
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

    private void DrawLeaf(DockPart leaf, int n, bool fold)
    {
        var tabs = leaf.Tabs.Where(panels.Visible).ToList();
        var open = tabs.Contains(leaf.Open) ? leaf.Open : tabs[0];
        if (plugin.Flashes(open))
        {
            // The whole window for a single part: one that is docked also has the edge that changes its size.
            var alone = Dock.Root.Leaves().Count(l => l.Tabs.Exists(panels.Visible)) == 1;
            var (from, size) = alone ? (At, DrawnSize) : (leaf.At, leaf.Size);
            var corners = alone && Glued ? plugin.Window.Corners(Dock.Beside) : ImDrawFlags.RoundCornersAll;
            plugin.Theme.Flash(
                plugin.Config.FlashWindow,
                ImGui.GetWindowDrawList(),
                from,
                from + size,
                Fade,
                UI.Draw.Px(alone ? 12 : 6),
                corners
            );
        }

        ImGui.SetCursorScreenPos(leaf.At);
        using var child = ImRaii.Child(
            "part" + n,
            Vector2.Max(leaf.Size, Vector2.One),
            false,
            ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
        );
        if (!child)
            return;
        using (ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * Math.Max(0.001f, Fade)))
            Top(leaf, tabs, open, leaf.Size.X, fold);
        using var id = ImRaii.PushId(open);
        var panel = panels.All[open];
        panel.Draw(leaf.Size, Panels.Head, Fade);
        if (open == Convs.Pinned && panels.Fitting > 0 && --panels.Fitting == 0)
            Fit(panel.Beyond);
        if (panel.Input.Active || ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows))
            plugin.Looking(open, panel.Input.Active);
    }

    // Taller, so that all of what was pinned is in sight: there is no scrolling while clicks go through.
    private void Fit(float more)
    {
        if (more < 1 || Fixed || Folded || Dock.Small || Dock.Locked || !Dock.Alone())
            return;
        var most = Screens.Of(At, DrawnSize).Size.Y * 0.7f;
        if (DrawnSize.Y < most)
            Place(At, DrawnSize with { Y = Math.Min(most, DrawnSize.Y + MathF.Ceiling(more)) });
    }

    private void Tabs(DockPart leaf, List<string> tabs, string open, float room, float tall)
    {
        var t = plugin.Theme;
        var folded = Folded;
        var gap = UI.Draw.Px(3);
        var pad = UI.Draw.Px(tabs.Count > 1 ? 7 : 6);
        var x = UI.Draw.Px(4);
        var plus = !folded && !LetsThrough && !plugin.HidesTells && tabs.Exists(Convs.IsTell) && room > UI.Draw.Px(110);
        if (plus)
            room -= tall + gap;
        bool Counts(string c) => plugin.Unseen(c) > 0 && (folded || c != open || plugin.Waits(c));
        float Badge(string c) =>
            Counts(c) ? UI.Draw.Size(Count(c), true).X + UI.Draw.Px(10)
            : c != open && plugin.Unanswered(c) ? UI.Draw.Px(13)
            : 0;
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
            Jump(left, false, before);
        if (more)
            Jump(right, true, after);
        for (var i = 0; i < tabs.Count; i++)
        {
            var conv = tabs[i];
            var w = widths[i];

            ImGui.SetCursorPos(new Vector2(x, UI.Draw.Px(3)));
            var at = ImGui.GetCursorScreenPos();
            panels.Middle(conv, at.X + (w / 2));
            ImGui.InvisibleButton("tab" + conv, new Vector2(w, tall));
            var hover = ImGui.IsItemHovered() && !onArrow;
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
                if (folded)
                    Svc.Framework.RunOnTick(() => Fold(false));
                else if (conv == open)
                    Type(conv);
            }
            Menu(conv);
            var dl = ImGui.GetWindowDrawList();
            var here = conv == open;
            if (tabs.Count > 1 && (here || hover))
                dl.AddRectFilled(at, at + new Vector2(w, tall), Theme.Alpha(t.Raise, here ? 1 : 0.6f), UI.Draw.Px(7));
            var flash = plugin.Flashes(conv);
            var faint = ImGui.GetStyle().Alpha;
            if (flash)
                Theme.Soft(dl, at, at + new Vector2(w, tall), Theme.Alpha(t.Lit(Theme.Pulse()), faint), UI.Draw.Px(7));
            var badge = Badge(conv);
            var name = UI.Draw.Fit(Label(conv), Math.Max(1, w - (pad * 2) - badge));
            if (hover && plugin.Unanswered(conv))
                UI.Draw.Tip(Names.Of(conv) + "\nYou haven't answered yet");
            else if (hover && name != Names.Of(conv))
                UI.Draw.Tip(Names.Of(conv));
            UI.Draw.Text(
                new Vector2(at.X + pad, UI.Draw.Top(at.Y + (tall / 2))),
                flash ? Theme.Alpha(t.On, faint) : Theme.Alpha(t.Colour(Names.ColourOf(conv)), (here ? 1 : 0.75f) * faint),
                name
            );
            if (badge > 0 && !Counts(conv))
                UI.Draw.Icon(
                    FontAwesomeIcon.Reply,
                    at + new Vector2(w - UI.Draw.Px(10), tall / 2),
                    Theme.Alpha(t.Dim, faint),
                    UI.Draw.Px(8)
                );
            else if (badge > 0)
            {
                var s = Count(conv);
                var size = UI.Draw.Size(s, true);
                var (h, bw) = (size.Y + UI.Draw.Px(1), Math.Max(size.Y + UI.Draw.Px(1), size.X + UI.Draw.Px(6)));
                var o = at + new Vector2(w - bw - UI.Draw.Px(3), (tall - h) / 2);
                UI.Draw.Count(o, new Vector2(bw, h), flash ? t.On : t.Accent, flash ? t.Accent : t.On, s);
            }

            x += w + gap;
        }

        ImGui.PopClipRect();
        if (plus)
            Plus(open, new Vector2(Math.Min(x, start.X - ImGui.GetWindowPos().X + view + gap), UI.Draw.Px(3)), tall);
        if (less)
            Edge(left, false, before);
        if (more)
            Edge(right, true, after);

        void Jump(Vector2 mid, bool on, OutOfView there)
        {
            var (from, to) = EdgeSpot(mid, on, there.Count);
            ImGui.SetCursorScreenPos(from);
            var hit = ImGui.InvisibleButton(on ? "further" : "back", to - from);
            if (ImGui.IsItemHovered())
            {
                onArrow = true;
                UI.Draw.Tip(there.Tip(on));
            }
            if (!hit)
                return;
            if (there.Next(on) is not { } next)
            {
                leaf.Scroll += view * (on ? 0.8f : -0.8f);
                return;
            }

            leaf.Open = next;
            if (Dock.Find(next) is { } real)
                real.Open = next;
            plugin.Unnoticed.Opened(next);
            if (folded)
                Svc.Framework.RunOnTick(() => Fold(false));
        }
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

    private void Edge(Vector2 mid, bool right, OutOfView there)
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
        UI.Draw.Icon(right ? FontAwesomeIcon.ChevronRight : FontAwesomeIcon.ChevronLeft, mid, ink, UI.Draw.Px(8));
        if (count.Length > 0)
            UI.Draw.Text(
                new Vector2(mid.X + (right ? -UI.Draw.Px(5) - number.X : UI.Draw.Px(5)), UI.Draw.Top(mid.Y, true)),
                ink,
                count,
                true
            );
    }

    private string Count(string conv) => Math.Min(99, plugin.Unseen(conv)).ToString();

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
        if ((!Dock.Alone() || Glued) && ImGui.Selectable("Move to its own window"))
            Svc.Framework.RunOnTick(() => panels.Separate(conv));
        if (panels.All.GetValueOrDefault(conv) is { CanType: true } p && ImGui.Selectable(p.Typing ? "Hide text box" : "Show text box"))
            p.ToggleBox();
        if (!Joined && ImGui.Selectable(Dock.Fades ? "Keep it in sight" : "Fade out when quiet"))
        {
            Dock.Fades = !Dock.Fades;
            Stir();
            plugin.Save();
        }

        if (!Glued && !Joined && ImGui.Selectable(Dock.OnTop ? "Don't keep on top" : "Keep on top"))
        {
            Dock.OnTop = !Dock.OnTop;
            plugin.Save();
        }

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

        if (Convs.IsTab(conv) && ImGui.Selectable("Edit this tab…"))
            plugin.Settings.EditTab(conv);
        if (plugin.Unanswered(conv) && ImGui.Selectable("No answer needed"))
            plugin.NeedsNoAnswer(conv);
        if (ImGui.Selectable("Back to the main window"))
            plugin.Window.TogglePop(conv);
        if (conv == Convs.Pinned && ImGui.Selectable("Unpin everything"))
            plugin.Window.UnpinAll();
        if (Convs.IsTell(conv) && ImGui.Selectable("Close this tell"))
            plugin.Window.ClosePop(conv);
    }

    public static void Mark(Plugin plugin, Vector2 at, Vector2 size, DockSide side, string words = "")
    {
        var t = plugin.Theme;
        var dl = ImGui.GetForegroundDrawList(ImGui.GetWindowViewport());
        var part = size * 0.42f;
        var (from, to) = (at, at + size);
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
        if (words.Length == 0)
            return;
        var wide = UI.Draw.Size(words);
        var pad = new Vector2(UI.Draw.Px(8), UI.Draw.Px(3));
        var label = UI.Draw.Round(mid + new Vector2(-wide.X / 2, UI.Draw.Px(22)));
        dl.AddRectFilled(label - pad, label + wide + pad, t.Accent, UI.Draw.Px(8));
        dl.AddText(label, t.On, words);
    }
}
