using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed class SidePanel : Window
{
    public const string Looking = "looking",
        Zone = "zone",
        Pairs = "pairs";
    private static readonly string[] All = [Looking, Zone, Pairs];
    private const float MinWidth = 150,
        MaxWidth = 420;

    private readonly Plugin plugin;
    private IDisposable? style;
    private float tabs,
        panel;
    private readonly SideList list;
    private bool pulling;

    public bool OnLeft { get; private set; }
    public uint Key { get; private set; }
    public (Vector2 At, Vector2 Size) Drawn { get; private set; }

    public Vector2 Pointer { get; private set; }

    public string Tab => Here(plugin.Config.SideTab) ? plugin.Config.SideTab : "";

    public bool Has(string tab) =>
        tab switch
        {
            Looking => plugin.Config.Watchers,
            Zone => plugin.Config.ZoneTab,
            Pairs => HasPairs,
            _ => false,
        };

    // Not in a window of its own.
    private bool Here(string tab) => Has(tab) && !plugin.IsPopped(Convs.Side + tab);

    // Whether that list can be seen anywhere.
    public bool Shows(string tab) => (DrawConditions() && Tab == tab) || plugin.Panels.Showing(Convs.Side + tab);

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
        list = new SideList(plugin);
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    public void Show(string tab)
    {
        list.StopFinding();
        plugin.Config.SideTab = tab;
        plugin.SavePlaces();
        if (tab.Length > 0 && plugin.IsPopped(Convs.Side + tab))
            plugin.Panels.Raise(Convs.Side + tab);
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
        tabs = UI.Draw.Px(27);
        var want = UI.Draw.Px(Math.Clamp(plugin.Config.SideWidth, MinWidth, MaxWidth));
        // Decided by the open width also while closed, so the tabs don't jump across when one is opened.
        // And not by a popout that comes and goes either.
        var room = chat.Room;
        var right = view.Pos.X + view.Size.X - (room.At.X + room.Size.X);
        var left = room.At.X - view.Pos.X;
        OnLeft = right < tabs + want && left > right;
        panel = Tab.Length > 0 ? Math.Max(UI.Draw.Px(MinWidth), Math.Min(want, (OnLeft ? left : right) - tabs)) : 0;

        var size = new Vector2(
            tabs + panel,
            panel > 0 ? Math.Min(chat.Height, Math.Max(TabsHeight() + UI.Draw.Px(5), list.Height(Convs.Side + Tab))) : TabsHeight()
        );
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
        var opened = Tab;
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

        foreach (var id in All.Where(Here))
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

        if (panel <= 0 || opened != Tab || plugin.Window.Fade <= 0.01f)
            return;
        var origin = new Vector2(OnLeft ? 0 : tabs, 0);
        if (!plugin.Config.Locked)
            Grip(at + origin, tall);
        var edge = (OnLeft ? Drawn.At.X : Drawn.At.X + Drawn.Size.X, OnLeft);
        list.Draw(Convs.Side + opened, origin, new Vector2(panel, tall), plugin.Window.Fade, edge, true);
    }

    private void SideTab(string id, FontAwesomeIcon icon, int count, string tip, float x, ref float y, bool lit)
    {
        var t = plugin.Theme;
        var size = new Vector2(tabs - UI.Draw.Px(1), TabHeight(count));
        ImGui.SetCursorPos(new Vector2(x + (OnLeft ? UI.Draw.Px(1) : 0), y));
        var at = ImGui.GetCursorScreenPos();
        var on = Tab == id;
        if (ImGui.InvisibleButton(id, size) && !plugin.Panels.Sliding)
            Show(on ? "" : id);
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
        if (ImGui.Selectable("Pop out"))
            plugin.Window.TogglePop(conv);
    }

    private void Grip(Vector2 at, float tall)
    {
        var w = UI.Draw.Px(5);
        var x = OnLeft ? 0 : panel - w;
        ImGui.SetCursorScreenPos(at + new Vector2(x, UI.Draw.Px(12)));
        ImGui.InvisibleButton("width", new Vector2(w, Math.Max(1, tall - UI.Draw.Px(24))));
        var held = ImGui.IsItemActive();
        if (held || ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
            ImGui
                .GetWindowDrawList()
                .AddRectFilled(
                    at + new Vector2(x + UI.Draw.Px(1), UI.Draw.Px(12)),
                    at + new Vector2(x + UI.Draw.Px(3), tall - UI.Draw.Px(12)),
                    C(plugin.Theme.Accent, 0.6f),
                    UI.Draw.Px(1)
                );
        }

        if (held)
            plugin.Config.SideWidth = Math.Clamp(
                (OnLeft ? at.X + panel - ImGui.GetMousePos().X : ImGui.GetMousePos().X - at.X) / UI.Draw.Scale,
                MinWidth,
                MaxWidth
            );
        else if (pulling)
            plugin.SavePlaces();
        pulling = held;
    }
}
