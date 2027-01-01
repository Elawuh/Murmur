using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class PanelWindow : Window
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
    private readonly ImGuiWindowClass own = Screens.Class(++classes);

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
    private DateTime stirred = DateTime.UtcNow;
    private (Vector2 At, float Side) through;

    // Which end of the edge is held, before or after the middle.
    private int pulled;

    private bool LetsThrough => Dock.ClickThrough && !Joined && !Folded && !Dock.Small;

    // 1 is there, 0 is faded out.
    public float Shown { get; private set; } = 1;
    public bool Gone => Shown <= 0;
    private float Fade => Glued ? plugin.Window.Fade : 1;
    private int? spot;
    private bool started;

    public PanelWindow(Plugin plugin, Panels panels, Dock dock)
        : base($"Murmur###MurmurPop{dock.Id}")
    {
        (this.plugin, this.panels, Dock) = (plugin, panels, dock);
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
        shrink = new Shrinker(plugin);
        tells = new TellPicker(plugin);
    }

    // Beside the chat and its side tabs, one next to the other for as long as there is room.
    private void FirstPlace()
    {
        var pins = Dock.Find(Convs.Pinned) is not null;
        var list = Dock.Tabs().All(Convs.IsSide);
        (Size, SizeCondition) = (
            pins ? UI.Draw.WindowSize(380, 90)
            : list ? UI.Draw.WindowSize(230, 240)
            : UI.Draw.WindowSize(280, 220),
            ImGuiCond.FirstUseEver
        );
        var (chat, side) = (plugin.Window, plugin.Side);
        var whole = chat.Whole;
        var view = Screens.Of(whole.At, whole.Size);
        var size = Size.Value * ImGuiHelpers.GlobalScale;
        var step = size.X + UI.Draw.Px(8);
        var beside = UI.Draw.Px(35 + (side.Tab.Length > 0 ? side.Wide : 0));
        var from = side.OnLeft ? whole.At.X - beside - size.X : whole.At.X + whole.Size.X + beside;
        var room = side.OnLeft ? from - view.Pos.X : view.Pos.X + view.Size.X - from - size.X;
        var fits = Math.Max(1, 1 + (int)(room / step));
        // Further ones a little lower, so that the names of those behind stay in sight.
        Vector2 Nth(int n)
        {
            var (down, x) = (n / fits * UI.Draw.Px(28), from + (n % fits * step * (side.OnLeft ? -1 : 1)));
            var fitsBelow = chat.At.Y + down + size.Y <= view.Pos.Y + view.Size.Y;
            var at = new Vector2(x, fitsBelow ? chat.At.Y + down : chat.At.Y - down);
            return Vector2.Clamp(at, view.Pos, Vector2.Max(view.Pos, view.Pos + view.Size - size));
        }
        spot ??= Enumerable.Range(0, 40).FirstOrDefault(n => !panels.At(Nth(n), this));
        Position = Nth(spot.Value);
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
        plugin.SavePlaces();
    }

    public void Stir() => stirred = DateTime.UtcNow;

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
        var quiet = (DateTime.UtcNow - stirred).TotalSeconds > c.PopoutFade;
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
        plugin.SavePlaces();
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
        plugin.SavePlaces();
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
        var (_, least, before, after) = Length();
        var (from, to) = Docks.Along(Dock, Upright ? tall : wide, least, before, after);
        return Dock.Beside switch
        {
            DockSide.Left => (chat.At + new Vector2(-thick, from), new Vector2(thick, to - from)),
            DockSide.Right => (chat.At + new Vector2(wide, from), new Vector2(thick, to - from)),
            DockSide.Above => (chat.At + new Vector2(from, -thick), new Vector2(to - from, thick)),
            _ => (chat.At + new Vector2(from, tall), new Vector2(to - from, thick)),
        };
    }

    private bool Upright => Dock.Beside is DockSide.Left or DockSide.Right;

    // Of the side it is docked to. Only what is above and below can reach over what is left and right.
    private (float Full, float Least, float Before, float After) Length()
    {
        var chat = plugin.Window;
        var least = Docks.Least(Dock.Root, new Vector2(UI.Draw.Px(150), UI.Draw.Px(110)), Panels.Gap);
        return Upright ? (chat.Height, least.Y, 0, 0) : (chat.Width, least.X, panels.Beside(DockSide.Left), panels.Beside(DockSide.Right));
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
        if (plugin.Config.IsLocked(Dock))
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

    private bool Jumps()
    {
        foreach (var leaf in Dock.Root.Leaves())
            if (panels.All.GetValueOrDefault(leaf.Open) is { TakesMouse: true })
                return true;
        return false;
    }

    public override void PostDraw()
    {
        if (shrink.Step(WindowName, (Dock.BubbleAt ?? At) + new Vector2(UI.Draw.Px(17), UI.Draw.Px(25))))
            ToBubble();
        if (Shown is > 0 and < 1)
            Shrinker.Fade(WindowName, Shown);
        if (LetsThrough)
        {
            ClickThrough.Apply(WindowName, ClickThrough.Takes(through.At, new Vector2(through.Side)) || Jumps());
            if (Glued && ClickThrough.Hovers(At, DrawnSize))
                plugin.Window.Wake();
        }
        style?.Dispose();
        style = null;
    }

    public override unsafe void Draw()
    {
        using var _ = plugin.Cost.Of(Part.Popouts);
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
        if (panels.Barred == Dock.Id)
            MarkLocked();
    }

    // Nothing can be dropped here, which would be a riddle otherwise.
    private void MarkLocked()
    {
        var t = plugin.Theme;
        var dl = ImGui.GetForegroundDrawList(ImGui.GetWindowViewport());
        var in3 = new Vector2(UI.Draw.Px(3));
        dl.AddRect(At + in3, At + DrawnSize - in3, t.Dim, UI.Draw.Px(9), ImDrawFlags.None, Math.Max(1, UI.Draw.Px(1.5f)));
        Say(dl, At + (DrawnSize / 2), FontAwesomeIcon.Lock, plugin.Config.CtrlUnlocks ? "Hold Ctrl to dock" : "Locked", t.Raise, t.Ink);
    }

    private static void Say(ImDrawListPtr dl, Vector2 mid, FontAwesomeIcon icon, string words, uint back, uint ink)
    {
        dl.AddCircleFilled(mid, UI.Draw.Px(15), back);
        UI.Draw.Icon(icon, mid, ink, UI.Draw.Px(14), dl);
        if (words.Length == 0)
            return;
        var wide = UI.Draw.Size(words);
        var pad = new Vector2(UI.Draw.Px(8), UI.Draw.Px(3));
        var label = UI.Draw.Round(mid + new Vector2(-wide.X / 2, UI.Draw.Px(22)));
        dl.AddRectFilled(label - pad, label + wide + pad, back, UI.Draw.Px(8));
        dl.AddText(label, ink, words);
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

        if (plugin.Config.IsLocked(Dock) || Folded)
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
        var mouse = ImGui.GetMousePos();
        // At its ends it is pulled both ways.
        var along = flat ? (Pos: mouse.Y - from.Y, Full: DrawnSize.Y) : (Pos: mouse.X - from.X, Full: DrawnSize.X);
        var held = ImGui.IsItemActive();
        if (!held || ImGui.IsItemActivated())
            pulled =
                along.Pos < UI.Draw.Px(18) ? -1
                : along.Pos > along.Full - UI.Draw.Px(18) ? 1
                : 0;
        if (held && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 1))
        {
            Dock.Thick = side switch
            {
                DockSide.Left => to.X - mouse.X,
                DockSide.Right => mouse.X - from.X,
                DockSide.Above => to.Y - mouse.Y,
                _ => mouse.Y - from.Y,
            };
            var (full, least, before, after) = Length();
            var reached = flat ? mouse.Y - plugin.Window.At.Y : mouse.X - plugin.Window.At.X;
            if (pulled != 0)
                Docks.Pull(Dock, pulled > 0, reached, full, least, before, after, UI.Draw.Px(10));
        }

        if (ImGui.IsItemDeactivated())
        {
            Dock.Thick = Thick;
            plugin.SavePlaces();
        }

        if (!ImGui.IsItemHovered() && !ImGui.IsItemActive())
            return;
        // The two that go down to the right, or the other two.
        var falling = (side is DockSide.Right or DockSide.Below) == pulled > 0;
        ImGui.SetMouseCursor(
            pulled != 0 ? (falling ? ImGuiMouseCursor.ResizeNwse : ImGuiMouseCursor.ResizeNesw)
            : flat ? ImGuiMouseCursor.ResizeEw
            : ImGuiMouseCursor.ResizeNs
        );
        if (pulled != 0)
        {
            var end = flat
                ? new Vector2(at.X + (size.X / 2), pulled > 0 ? to.Y : from.Y)
                : new Vector2(pulled > 0 ? to.X : from.X, at.Y + (size.Y / 2));
            var inward = (flat ? new Vector2(0, -pulled) : new Vector2(-pulled, 0)) * UI.Draw.Px(12);
            dl.AddCircleFilled(end + inward, UI.Draw.Px(3.5f), t.Accent);
        }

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
            tabs.OrderBy(c => c == open ? 0 : 1)
                .Select(c =>
                    Convs.IsSide(c)
                        ? SideList.CountText(plugin, c)
                        : Names.Of(c) + (plugin.Unseen(c) is > 0 and var n ? $", {n} unread" : "")
                )
        );
        var flash = tabs.Exists(plugin.Flashes);
        var many = Convs.IsTell(open) && tabs.Count(Convs.IsTell) > 1;
        if (
            Bubble.Button(
                plugin,
                tabs.Sum(c => c == Convs.Looking ? plugin.Watchers.Count : plugin.Store.Unread(c)),
                flash,
                many || !Convs.IsTell(open),
                names,
                (at, side, alpha) =>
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
                }
            )
        )
            Svc.Framework.RunOnTick(Restore);
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left) && !plugin.Config.IsLocked(Dock))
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
                UI.Draw.Tip(Names.Full(conv) + (plugin.Unseen(conv) is > 0 and var n ? $"\n{n} unread" : ""));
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
        leaf.Head = Panels.Head;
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
            if (leaf.Style == TabStyle.Stacked)
                Stacked(leaf, tabs, open, x - UI.Draw.Px(8), side);
            else if (leaf.IsBeside())
                Title(leaf, open, x - UI.Draw.Px(8), side);
            else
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

        if (Convs.IsSide(p.Conv))
        {
            if (corner)
                yield return new("hide", FontAwesomeIcon.Minus, "Minimise", () => Svc.Framework.RunOnTick(Minimise));
            foreach (var o in p.Row.Shared(p.Conv, p.Input, () => { }, Dock).Where(o => o.Id is "names" or "lock"))
                yield return o;
            if (corner && !Joined)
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
        if (!plugin.Config.IsLocked(Dock))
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
                plugin.SavePlaces();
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
        leaf.Style = StyleOf(leaf, tabs, panels.All[open]);
        leaf.List = leaf.IsBeside() ? ListWidth(leaf, tabs) : 0;
        var panel = panels.All[open];
        if (leaf.List > 0)
        {
            using (ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * Math.Max(0.001f, Fade)))
                List(leaf, tabs, open);
            ImGui.SetCursorPos(new Vector2(leaf.List, 0));
            using var rest = ImRaii.Child(
                "rest",
                Vector2.Max(leaf.Size - new Vector2(leaf.List, 0), Vector2.One),
                false,
                ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
            );
            if (rest)
                Chat(leaf, tabs, open, leaf.Size - new Vector2(leaf.List, 0), fold);
        }
        else
            Chat(leaf, tabs, open, leaf.Size, fold);
        if (open == Convs.Pinned && panels.Fitting > 0 && --panels.Fitting == 0)
            Fit(panel.Beyond);
        if (panel.Input.Active || ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows))
            plugin.Looking(open, panel.Input.Active);
    }

    private void Chat(DockPart leaf, List<string> tabs, string open, Vector2 size, bool fold)
    {
        using (ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * Math.Max(0.001f, Fade)))
            Top(leaf, tabs, open, size.X, fold);
        using var id = ImRaii.PushId(open);
        panels.All[open].Draw(size, leaf.Head, Fade);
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

    private string Count(string conv) => Math.Min(99, plugin.Unseen(conv)).ToString();

    private void Type(string conv)
    {
        if (panels.All[conv] is { Typing: true } p)
            p.Input.Focus();
        else if (Names.ReplyTarget(conv) is { } target)
            plugin.Window.Focus(target, "");
    }

    public static void Mark(Plugin plugin, Vector2 at, Vector2 size, DockSide side, string words = "")
    {
        var t = plugin.Theme;
        var dl = ImGui.GetForegroundDrawList(ImGui.GetWindowViewport());
        var part = size * (words.Length == 0 ? 0.5f : 0.42f);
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
        Say(dl, (from + to) / 2, icon, words, t.Accent, t.On);
    }
}
