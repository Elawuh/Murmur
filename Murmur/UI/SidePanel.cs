using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

public sealed class SidePanel : Window
{
    public const string Looking = "looking",
        Zone = "zone",
        Pairs = "pairs",
        Online = "online";
    private static readonly string[] All = [Looking, Zone, Pairs, Online];
    private const float MinWidth = 130,
        MaxWidth = 420;

    // How tall one of several is, at least.
    private const float Least = 65;

    private readonly Plugin plugin;
    private IDisposable? style;
    private float tabs,
        panel;
    private readonly Dictionary<string, SideList> lists;
    private readonly Dictionary<string, float> middles = [];
    private List<string> open = [];
    private List<float> needed = [],
        heights = [];
    private bool pulling;
    private (bool Wide, bool High) pulled;
    private Vector2 grabbed;

    public bool OnLeft { get; private set; }
    public uint Key { get; private set; }
    private float LeastHeight => Math.Max(TabsHeight() + UI.Draw.Px(5), UI.Draw.Px(open.Count > 1 ? 20 + (Least * open.Count) : 90));

    public (Vector2 At, Vector2 Size) Drawn { get; private set; }

    public Vector2 Pointer { get; private set; }

    public float Wide => SizeOf(Opened()).Wide;

    public void PutBack()
    {
        plugin.Config.SideSizes.Clear();
        (plugin.Config.SideWidth, plugin.Config.SideHeight) = (200, 0);
    }

    // Several that were never given a size are as wide as the first one was.
    private SideSize SizeOf(List<string> tabs)
    {
        var c = plugin.Config;
        return c.SideSizes.GetValueOrDefault(SizeKey(tabs))
            ?? new SideSize
            {
                Wide = tabs.Count > 1 ? SizeOf([Chosen().Find(tabs.Contains) ?? tabs[0]]).Wide : c.SideWidth,
                Tall = c.SideHeight,
            };
    }

    private void Keep(SideSize size) => plugin.Config.SideSizes[SizeKey(open)] = size;

    private static string SizeKey(List<string> tabs) => string.Join('+', All.Where(tabs.Contains));

    private IEnumerable<string> Rail => TabOrder.Of(plugin.Config.SideOrder, All).Where(Here);

    // The one on top, when there are more.
    public string Tab => Opened() is [var top, ..] ? top : "";

    public bool IsOpened(string tab) => Opened().Contains(tab);

    // In the same order as their tabs.
    private List<string> Opened()
    {
        var all = Chosen();
        return all.Count > 1 ? [.. Rail.Where(all.Contains)] : all;
    }

    private List<string> Chosen() => [.. plugin.Config.SideToo.Prepend(plugin.Config.SideTab).Where(Here).Distinct()];

    public bool Has(string tab) =>
        tab switch
        {
            Looking => plugin.Config.Watchers,
            Zone => plugin.Config.ZoneTab,
            Pairs => HasPairs,
            Online => plugin.Config.OnlineTab && !Svc.ClientState.IsPvP,
            _ => false,
        };

    // Not in a window of its own.
    private bool Here(string tab) => Has(tab) && !plugin.IsPopped(Convs.Side + tab);

    // Whether that list can be seen anywhere.
    public bool Shows(string tab) => (DrawConditions() && IsOpened(tab)) || plugin.Panels.Showing(Convs.Side + tab);

    public bool HasPairs => plugin.Config.PairTab && ReadsPairs;
    public bool ReadsPairs => plugin.People.HasSync && !Svc.ClientState.IsPvP;

    public bool Full { get; private set; }

    private static float Top => UI.Draw.Px(14);

    public SidePanel(Plugin plugin)
        : base(
            "###MurmurSide",
            ImGuiWindowFlags.NoDecoration
                | ImGuiWindowFlags.NoBackground
                | ImGuiWindowFlags.NoMove
                | ImGuiWindowFlags.NoScrollWithMouse
                | ImGuiWindowFlags.NoFocusOnAppearing
                | ImGuiWindowFlags.NoNav
                | ImGuiWindowFlags.NoSavedSettings
                | ImGuiWindowFlags.NoDocking
        )
    {
        this.plugin = plugin;
        lists = All.ToDictionary(id => id, _ => new SideList(plugin));
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    // In place of the one that is open, or of the last of them.
    public void Show(string tab)
    {
        var now = Chosen();
        Open(
            tab.Length == 0 ? []
            : now.Contains(tab) ? now
            : [.. now.SkipLast(1), tab]
        );
        if (tab.Length > 0 && plugin.IsPopped(Convs.Side + tab))
            plugin.Panels.Raise(Convs.Side + tab);
    }

    public void ShowToo(string tab) => Open([.. Chosen().Where(t => t != tab), tab]);

    private void Close(string tab) => Open([.. Chosen().Where(t => t != tab)]);

    public bool OnTabs(Vector2 at, float margin)
    {
        var from = Drawn.At + new Vector2(OnLeft ? panel : 0, 0);
        return at.X >= from.X - margin
            && at.X <= from.X + tabs + margin
            && at.Y >= from.Y - margin
            && at.Y <= from.Y + Drawn.Size.Y + margin;
    }

    // Held at that height. Whether it went to another place.
    public bool Slide(string id, float y)
    {
        var seen = Rail.ToList();
        var others = seen.Where(t => t != id).ToList();
        var to = others.Count(t => middles.GetValueOrDefault(t) < y);
        if (others.Count == 0 || seen.IndexOf(id) is var now && (now < 0 || now == to))
            return false;
        plugin.Config.SideOrder = TabOrder.Move(TabOrder.Of(plugin.Config.SideOrder, All), id, others, to);
        plugin.SavePlaces();
        return true;
    }

    private void Open(List<string> tabs)
    {
        foreach (var (tab, list) in lists)
            if (!tabs.Contains(tab))
                list.StopFinding();
        (plugin.Config.SideTab, plugin.Config.SideToo) = (tabs.FirstOrDefault() ?? "", tabs.Skip(1).ToList());
        plugin.SavePlaces();
    }

    public override bool DrawConditions() =>
        plugin.Config.Shown
        && !plugin.Window.Away
        && !plugin.Config.InDutyLayout
        && ChatWindow.GameReady
        && plugin.Window.Width > 0
        && All.Any(Here);

    public override void PreDraw()
    {
        var chat = plugin.Window;
        var whole = chat.Whole;
        var (start, end) = (whole.At.X, whole.At.X + whole.Size.X);
        var view = Screens.Of(chat.At, new Vector2(chat.Width, chat.Height));
        open = Opened();
        tabs = UI.Draw.Px(27);
        var given = SizeOf(open);
        var want = UI.Draw.Px(Math.Clamp(given.Wide, MinWidth, MaxWidth));
        var widest = UI.Draw.Px(Math.Clamp(All.Where(Here).Max(id => SizeOf([id]).Wide), MinWidth, MaxWidth));
        // Decided by the widest also while closed, so the tabs don't jump across when one is opened.
        // And not by a popout that comes and goes either.
        var room = chat.Room;
        var right = view.Pos.X + view.Size.X - (room.At.X + room.Size.X);
        var left = room.At.X - view.Pos.X;
        OnLeft = right < tabs + Math.Max(widest, want) && left > right;
        panel = open.Count > 0 ? Math.Max(UI.Draw.Px(MinWidth), Math.Min(want, (OnLeft ? left : right) - tabs)) : 0;

        var most = given.Tall is > 0 and var h ? Math.Min(chat.Height, Math.Max(UI.Draw.Px(h), LeastHeight)) : chat.Height;
        needed = open.ConvertAll(id => lists[id].Height(Convs.Side + id));
        var size = new Vector2(
            tabs + panel,
            panel > 0 ? Math.Min(most, Math.Max(TabsHeight() + UI.Draw.Px(5), needed.Sum())) : TabsHeight()
        );
        heights = SideSize.Split(needed, open.ConvertAll(id => given.Shares.GetValueOrDefault(id, 1)), size.Y, UI.Draw.Px(Least));
        Full = panel > 0 && size.Y >= chat.Height;
        var x = OnLeft ? start - size.X : end;
        x = Math.Clamp(x, view.Pos.X, Math.Max(view.Pos.X, view.Pos.X + view.Size.X - size.X));
        Drawn = (new Vector2(x, chat.At.Y), size);
        ImGui.SetNextWindowPos(Drawn.At, ImGuiCond.Always);
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii
                .PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero)
                .Push(ImGuiStyleVar.WindowMinSize, Vector2.One)
                .Push(ImGuiStyleVar.ItemSpacing, Vector2.Zero)
        );
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    private float LeastOf(int i) => Math.Min(UI.Draw.Px(Least), needed[i]);

    private static float TabHeight(int count) => UI.Draw.Px(count > 0 ? 37 : 27);

    private float TabsHeight() => Top + UI.Draw.Px(3) + All.Where(Here).Sum(id => TabHeight(SideList.Count(plugin, Convs.Side + id)));

    private uint C(uint colour, float alpha = 1) => Theme.Alpha(colour, alpha * plugin.Window.Fade);

    public override void Draw()
    {
        using var _ = plugin.Cost.Of(Part.SideTabs);
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))
            plugin.Window.Wake();
        Key = ImGuiP.GetCurrentWindow().ID;
        var t = plugin.Theme;
        var at = ImGui.GetWindowPos();
        var tall = ImGui.GetWindowHeight();
        var solid = plugin.Config.Opacity;
        var tabX = OnLeft ? panel : 0;
        var y = Top;
        if (panel > 0)
        {
            var from = at + new Vector2(OnLeft ? 0 : tabs, 0);
            ImGui
                .GetWindowDrawList()
                .AddRectFilled(
                    from,
                    from + new Vector2(panel, tall),
                    C(t.Bg, solid),
                    UI.Draw.Px(12),
                    OnLeft ? ImDrawFlags.RoundCornersLeft : ImDrawFlags.RoundCornersRight
                );
            var strip = at + new Vector2(tabX, 0);
            ImGui.GetWindowDrawList().AddRectFilled(strip, strip + new Vector2(tabs, tall), C(t.Side, solid));
        }

        foreach (var id in Rail)
        {
            var n = SideList.Count(plugin, Convs.Side + id);
            if (id == Looking)
                Pointer = at + new Vector2(OnLeft ? 0 : tabs + panel, y + (TabHeight(n) / 2));
            SideTab(
                id,
                SideList.Icon(Convs.Side + id),
                n,
                SideList.CountText(plugin, Convs.Side + id),
                tabX,
                ref y,
                id == Looking && n > 0
            );
        }

        if (panel <= 0 || !open.SequenceEqual(Opened()) || plugin.Window.Fade <= 0.01f)
            return;
        var origin = new Vector2(OnLeft ? 0 : tabs, 0);
        if (!plugin.Config.IsLocked(null))
            Grips(at + origin, tall);
        var edge = (OnLeft ? Drawn.At.X : Drawn.At.X + Drawn.Size.X, OnLeft);
        var top = 0f;
        for (var i = 0; i < open.Count; i++)
        {
            using var own = ImRaii.PushId(open[i]);
            var last = i == open.Count - 1;
            var end = last ? tall : MathF.Round(top + heights[i]);
            if (!last)
                Between(i, at + origin, end);
            lists[open[i]]
                .Draw(Convs.Side + open[i], origin + new Vector2(0, top), new Vector2(panel, end - top), plugin.Window.Fade, edge, true);
            top = end;
        }
    }

    // The line below one of them. Pulled, that one or the next gets more of the room.
    private void Between(int i, Vector2 at, float end)
    {
        var (inset, thick) = (UI.Draw.Px(8), UI.Draw.Px(8));
        ImGui.SetCursorScreenPos(at + new Vector2(inset, end - (thick * 0.75f)));
        ImGui.InvisibleButton("between", new Vector2(Math.Max(1, panel - (inset * 2)), thick));
        var held = ImGui.IsItemActive();
        if (held && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 1))
        {
            var size = SizeOf(open);
            var both = heights[i] + heights[i + 1];
            var (low, high) = (Math.Max(LeastOf(i), both - needed[i + 1]), Math.Min(needed[i], both - LeastOf(i + 1)));
            var now = heights.ToList();
            now[i] = Math.Clamp(ImGui.GetMousePos().Y - at.Y - heights.Take(i).Sum(), low, Math.Max(low, high));
            now[i + 1] = both - now[i];
            for (var n = 0; n < open.Count; n++)
                size.Shares[open[n]] = now[n] / now.Sum();
            Keep(size);
        }

        if (ImGui.IsItemDeactivated())
            plugin.SavePlaces();
        var lit = held || ImGui.IsItemHovered();
        if (lit)
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNs);
        var y = at.Y + end - UI.Draw.Px(2);
        ImGui
            .GetWindowDrawList()
            .AddRectFilled(
                new Vector2(at.X + inset, y),
                new Vector2(at.X + panel - inset, y + Math.Max(1, UI.Draw.Px(lit ? 2 : 1))),
                lit ? C(plugin.Theme.Accent) : C(plugin.Theme.Ink, 0.14f)
            );
    }

    private void SideTab(string id, FontAwesomeIcon icon, int count, string tip, float x, ref float y, bool lit)
    {
        var t = plugin.Theme;
        var size = new Vector2(tabs - UI.Draw.Px(1), TabHeight(count));
        ImGui.SetCursorPos(new Vector2(x + (OnLeft ? UI.Draw.Px(1) : 0), y));
        var at = ImGui.GetCursorScreenPos();
        middles[id] = at.Y + (size.Y / 2);
        var on = open.Contains(id);
        if (ImGui.InvisibleButton(id, size) && !plugin.Panels.Sliding)
        {
            if (on)
                Close(id);
            else if (ImGui.GetIO().KeyShift)
                ShowToo(id);
            else
                Show(id);
        }

        if (ImGui.IsItemActivated())
            plugin.Panels.Down(Convs.Side + id);
        Menu(Convs.Side + id);
        var hover = ImGui.IsItemHovered();
        if (hover)
            UI.Draw.Tip(tip);
        var dl = ImGui.GetWindowDrawList();
        if (panel <= 0)
            dl.AddRectFilled(
                at,
                at + size - new Vector2(0, UI.Draw.Px(2)),
                C(hover ? t.Raise : t.Side, plugin.Config.Opacity),
                UI.Draw.Px(8),
                OnLeft ? ImDrawFlags.RoundCornersLeft : ImDrawFlags.RoundCornersRight
            );
        else if (on || hover)
            dl.AddRectFilled(
                at + new Vector2(UI.Draw.Px(1), 0),
                at + size - new Vector2(UI.Draw.Px(1), UI.Draw.Px(2)),
                C(t.Raise, on ? 1 : 0.6f),
                UI.Draw.Px(8)
            );

        var colour =
            on || lit ? t.Accent
            : hover ? t.Ink
            : t.Dim;
        var alpha = lit ? 1 : plugin.Window.Fade;
        UI.Draw.Icon(icon, at + new Vector2(size.X / 2, UI.Draw.Px(12.5f)), Theme.Alpha(colour, alpha), UI.Draw.Px(12));
        if (count > 0)
        {
            var s = count.ToString();
            var line = UI.Draw.Size(s, true).Y;
            UI.Draw.Centred(at + new Vector2(0, UI.Draw.Px(20)), new Vector2(size.X, line), Theme.Alpha(colour, alpha), s, true);
        }

        y += TabHeight(count);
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
        var id = conv[Convs.Side.Length..];
        if (open.Count > 0 && !open.Contains(id) && ImGui.MenuItem("Open as well", "Shift+click"))
            ShowToo(id);
        if (ImGui.Selectable("Pop out"))
            plugin.Window.TogglePop(conv);
        if (plugin.Config.SideOrder.Count > 0 && ImGui.Selectable("Reset the order"))
        {
            plugin.Config.SideOrder.Clear();
            plugin.SavePlaces();
        }
    }

    // Its outer edge, the bottom, and both at once where they meet.
    private void Grips(Vector2 at, float tall)
    {
        var (t, dl, io) = (plugin.Theme, ImGui.GetWindowDrawList(), ImGui.GetIO());
        var (thick, corner, inset) = (UI.Draw.Px(6), UI.Draw.Px(16), UI.Draw.Px(12));
        var outer = OnLeft ? 0 : panel - thick;
        ImGui.SetCursorScreenPos(at + new Vector2(outer, inset));
        ImGui.InvisibleButton("width", new Vector2(thick, Math.Max(1, tall - inset - thick)));
        var (side, sideHeld) = (ImGui.IsItemHovered(), ImGui.IsItemActive());
        var started = ImGui.IsItemActivated();
        ImGui.SetCursorScreenPos(at + new Vector2(OnLeft ? 0 : inset, tall - thick));
        ImGui.InvisibleButton("height", new Vector2(Math.Max(1, panel - inset), thick));
        var (under, underHeld) = (ImGui.IsItemHovered(), ImGui.IsItemActive());
        started |= ImGui.IsItemActivated();
        var full = under && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);

        var mouse = io.MousePos;
        var edge = at + new Vector2(OnLeft ? 0 : panel, tall);
        var both = Math.Abs(mouse.X - edge.X) < corner && Math.Abs(mouse.Y - edge.Y) < corner;
        if (started)
            (pulled, grabbed) = ((sideHeld || both, underHeld || both), mouse - edge);
        var held = sideHeld || underHeld;
        var (wide, high) =
            held ? pulled
            : side || under ? (side || both, under || both)
            : (false, false);
        if (wide || high)
            ImGui.SetMouseCursor(
                !high ? ImGuiMouseCursor.ResizeEw
                : !wide ? ImGuiMouseCursor.ResizeNs
                : OnLeft ? ImGuiMouseCursor.ResizeNesw
                : ImGuiMouseCursor.ResizeNwse
            );
        var line = C(t.Accent, 0.6f);
        var (near, far) = (UI.Draw.Px(1), UI.Draw.Px(3));
        if (wide)
        {
            var x = OnLeft ? near : panel - far;
            dl.AddRectFilled(at + new Vector2(x, inset), at + new Vector2(x + far - near, tall - inset), line, near);
        }

        if (high)
            dl.AddRectFilled(at + new Vector2(inset, tall - far), at + new Vector2(panel - inset, tall - near), line, near);
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))
            Corner(edge, C(wide && high ? t.Accent : t.Dim, wide && high ? 1 : 0.7f));

        if (held && !full && (started || io.MouseDelta != Vector2.Zero))
        {
            var to = (mouse - grabbed - at) / UI.Draw.Scale;
            var size = SizeOf(open);
            if (pulled.Wide)
                size.Wide = Math.Clamp(OnLeft ? (panel / UI.Draw.Scale) - to.X : to.X, MinWidth, MaxWidth);
            if (pulled.High)
                size.Tall = to.Y * UI.Draw.Scale >= plugin.Window.Height ? 0 : Math.Max(to.Y, LeastHeight / UI.Draw.Scale);
            Keep(size);
        }

        if (full)
        {
            var size = SizeOf(open);
            size.Tall = 0;
            Keep(size);
        }

        if (full || (pulling && !held))
            plugin.SavePlaces();
        pulling = held;
    }

    // Two short lines across it.
    private void Corner(Vector2 edge, uint colour)
    {
        var inward = OnLeft ? 1 : -1;
        foreach (var far in new[] { 9, 13 })
        {
            var (a, b) = (UI.Draw.Px(far), UI.Draw.Px(3));
            ImGui
                .GetWindowDrawList()
                .AddLine(edge + new Vector2(inward * a, -b), edge + new Vector2(inward * b, -a), colour, Math.Max(1, UI.Draw.Px(1.2f)));
        }
    }
}
