using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class SidePanel : Window
{
    public const string Looking = "looking",
        Zone = "zone",
        Pairs = "pairs";
    private const float MinWidth = 150,
        MaxWidth = 420;

    private readonly Plugin plugin;
    private IDisposable? style;
    private float tabs,
        panel;
    private readonly List<Neighbours.Person> close = [],
        others = [];
    private string find = "";
    private bool finding,
        startFind;
    private bool pulling;

    public bool OnLeft { get; private set; }
    public uint Key { get; private set; }
    public (Vector2 At, Vector2 Size) Drawn { get; private set; }

    public Vector2 Pointer { get; private set; }

    public string Tab =>
        plugin.Config.SideTab switch
        {
            Looking when plugin.Config.Watchers => Looking,
            Zone when plugin.Config.ZoneTab => Zone,
            Pairs when HasPairs => Pairs,
            _ => "",
        };

    public bool HasPairs => plugin.Config.PairTab && ReadsPairs;
    public bool ReadsPairs => plugin.People.HasSync && !Svc.ClientState.IsPvP;

    public bool Full { get; private set; }

    private static float Head => UI.Draw.Px(28);

    private static float LineHeight => ImGui.GetTextLineHeight() + UI.Draw.Px(4);

    private static float Divider => UI.Draw.Px(20);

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
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    public void Show(string tab)
    {
        (plugin.Config.SideTab, finding) = (tab, false);
        plugin.Save();
    }

    public override bool DrawConditions() =>
        plugin.Config.Shown
        && !plugin.Window.Away
        && !plugin.Config.InDutyLayout
        && ChatWindow.GameReady
        && plugin.Window.Width > 0
        && (plugin.Config.Watchers || plugin.Config.ZoneTab || HasPairs);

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

        if (Tab == Zone)
            Sort();
        var size = new Vector2(
            tabs + panel,
            panel > 0 ? Math.Min(chat.Height, Math.Max(TabsHeight() + UI.Draw.Px(5), Head + ListHeight() + UI.Draw.Px(6))) : TabsHeight()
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

    private float ListHeight()
    {
        if (Tab == Zone)
            return (Math.Max(1, close.Count + others.Count) * LineHeight) + (close.Count > 0 && others.Count > 0 ? Divider : 0);
        if (Tab == Pairs)
            return PairListHeight();
        var (all, now) = (plugin.Watchers.All.Count, plugin.Watchers.Count);
        return ((all + (now == 0 ? 1 : 0)) * LineHeight) + (all > now ? Divider : 0);
    }

    private static float TabHeight(int count) => UI.Draw.Px(count > 0 ? 37 : 27);

    private float TabsHeight() =>
        Top
        + UI.Draw.Px(3)
        + (plugin.Config.Watchers ? TabHeight(plugin.Watchers.Count) : 0)
        + (plugin.Config.ZoneTab ? TabHeight(plugin.Neighbours.Count) : 0)
        + (HasPairs ? TabHeight(plugin.PairStats.Count) : 0);

    private uint C(uint colour, float alpha = 1) => Theme.Alpha(colour, alpha * plugin.Window.Fade);

    public override void Draw()
    {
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

        if (plugin.Config.Watchers)
        {
            var n = plugin.Watchers.Count;
            Pointer = at + new Vector2(OnLeft ? 0 : tabs + panel, y + (TabHeight(n) / 2));
            SideTab(Looking, FontAwesomeIcon.Eye, n, n > 0 ? $"{n} looking at you" : "Nobody is looking at you", tabX, ref y, n > 0);
        }

        if (plugin.Config.ZoneTab)
        {
            var n = plugin.Neighbours.Count;
            SideTab(Zone, FontAwesomeIcon.Users, n, n == 1 ? "1 player around you" : $"{n} players around you", tabX, ref y, false);
        }

        if (HasPairs)
        {
            var n = plugin.PairStats.Count;
            SideTab(Pairs, FontAwesomeIcon.Link, n, n == 1 ? "1 sync pair nearby" : $"{n} sync pairs nearby", tabX, ref y, false);
        }

        if (panel <= 0 || opened != Tab || plugin.Window.Fade <= 0.01f)
            return;
        var origin = new Vector2(OnLeft ? 0 : tabs, 0);
        if (!plugin.Config.Locked)
            Grip(at + origin, tall);
        var pad = UI.Draw.Px(6);
        var head = Head;
        var line = at + origin + new Vector2(UI.Draw.Px(12), (head - ImGui.GetTextLineHeight()) / 2);
        if (opened != Zone || !finding)
            UI.Draw.Text(
                line,
                C(t.Ink),
                opened switch
                {
                    Looking => "Looking at you",
                    Pairs => "Pairs",
                    _ => "Around you",
                }
            );
        if (opened == Zone)
            Finder(origin, head);
        if (opened == Pairs)
            PairTotal(origin, head);
        if (opened == Looking && plugin.Watchers.All.Count > plugin.Watchers.Count)
        {
            var side = UI.Draw.Px(20);
            ImGui.SetCursorPos(origin + new Vector2(panel - side - UI.Draw.Px(7), (head - side) / 2));
            if (
                UI.Draw.IconButton(
                    "clear",
                    FontAwesomeIcon.Broom,
                    "Clear the log",
                    side,
                    UI.Draw.Px(11),
                    t.Dim,
                    t.Raise,
                    plugin.Window.Fade
                )
            )
                plugin.Watchers.Clear();
        }

        ImGui.SetCursorPos(origin + new Vector2(pad, head));
        using var list = ImRaii.Child(opened, new Vector2(panel - (pad * 2), tall - head - pad), false, ImGuiWindowFlags.NoBackground);
        if (!list)
            return;
        if (opened == Looking)
            Watching();
        else if (opened == Pairs)
            PairList();
        else
            Around();
    }

    private void SideTab(string id, FontAwesomeIcon icon, int count, string tip, float x, ref float y, bool lit)
    {
        var t = plugin.Theme;
        var size = new Vector2(tabs - UI.Draw.Px(1), TabHeight(count));
        ImGui.SetCursorPos(new Vector2(x + (OnLeft ? UI.Draw.Px(1) : 0), y));
        var at = ImGui.GetCursorScreenPos();
        var on = Tab == id;
        if (ImGui.InvisibleButton(id, size))
            Show(on ? "" : id);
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
            var w = UI.Draw.Size(s, true);
            UI.Draw.Text(at + new Vector2(MathF.Round((size.X - w.X) / 2), UI.Draw.Px(20)), Theme.Alpha(colour, alpha), s, true);
        }

        y += TabHeight(count);
    }

    private void Finder(Vector2 origin, float head)
    {
        var t = plugin.Theme;
        var side = UI.Draw.Px(20);
        if (finding)
        {
            using var pad = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(UI.Draw.Px(6), UI.Draw.Px(1)));
            ImGui.SetCursorPos(origin + new Vector2(UI.Draw.Px(7), (head - ImGui.GetFrameHeight()) / 2));
            ImGui.SetNextItemWidth(panel - side - UI.Draw.Px(18));
            if (startFind)
                ImGui.SetKeyboardFocusHere();
            startFind = false;
            ImGui.InputTextWithHint("##find", "Find someone", ref find, 40);
            if (ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Escape))
                finding = false;
        }

        ImGui.SetCursorPos(origin + new Vector2(panel - side - UI.Draw.Px(7), (head - side) / 2));
        if (
            !UI.Draw.IconButton(
                "find",
                finding ? FontAwesomeIcon.Times : FontAwesomeIcon.Search,
                finding ? "Close" : "Find someone",
                side,
                UI.Draw.Px(11),
                t.Dim,
                t.Raise,
                plugin.Window.Fade
            )
        )
            return;
        (finding, startFind, find) = (!finding, !finding, "");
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
            plugin.Save();
        pulling = held;
    }

    private void Watching()
    {
        var t = plugin.Theme;
        var all = plugin.Watchers.All.ToArray();
        if (all.Length == 0)
        {
            Say("Nobody so far");
            return;
        }
        var width = ImGui.GetContentRegionAvail().X;
        var h = LineHeight;
        if (!all[0].Now)
            Say("Nobody right now");
        var log = false;
        for (var i = 0; i < all.Length; i++)
        {
            var w = all[i];
            if (!w.Now && !log)
            {
                log = true;
                Divide("Earlier", width);
            }

            if (!Row(i, w.Name, w.World, width, h, w.Now ? "" : $"Looked for {Long(w.Last - w.Since)}", out var from))
                continue;
            var end = UI.Draw.Px(18);
            if (w.Now)
                UI.Draw.Icon(FontAwesomeIcon.Eye, from + new Vector2(width - UI.Draw.Px(12), h / 2), C(t.Accent), UI.Draw.Px(10));
            else
            {
                var when = Clock(w.Last);
                var size = UI.Draw.Size(when, true);
                UI.Draw.Text(from + new Vector2(width - size.X - UI.Draw.Px(6), (h - size.Y) / 2), C(t.Dim), when, true);
                end = size.X + UI.Draw.Px(12);
            }

            var x = width - end;
            Moods(w.Name, w.World, from, h, ref x);
            NameArt.Text(
                from + new Vector2(UI.Draw.Px(6), UI.Draw.Px(2)),
                t.NamePaint(w.Name, t.Ink),
                UI.Draw.Fit(Names.Mask.Name(w.Name), x - UI.Draw.Px(8)),
                (w.Now ? 1 : 0.7f) * plugin.Window.Fade
            );
        }
    }

    private void Divide(string text, float width)
    {
        var t = plugin.Theme;
        var top = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(width, Divider));
        var label = UI.Draw.Size(text, true);
        UI.Draw.Text(top + new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)), C(t.Dim), text, true);
        var mid = MathF.Round(top.Y + UI.Draw.Px(5) + (label.Y / 2));
        ImGui
            .GetWindowDrawList()
            .AddLine(new Vector2(top.X + label.X + UI.Draw.Px(12), mid), new Vector2(top.X + width - UI.Draw.Px(6), mid), C(t.Dim, 0.3f));
    }

    private void Sort()
    {
        close.Clear();
        others.Clear();
        var word = finding ? find.Trim() : "";
        foreach (var p in plugin.Neighbours.All)
        {
            if (word.Length > 0 && !p.Name.Contains(word, StringComparison.OrdinalIgnoreCase))
                continue;
            (
                plugin.Config.FriendsFirst
                && (plugin.People.IsFriend(p.Name, p.World) || plugin.People.SyncedBy(p.Name, p.World).Length > 0)
                    ? close
                    : others
            ).Add(p);
        }
    }

    private void Around()
    {
        if (close.Count + others.Count == 0)
        {
            Say(plugin.Neighbours.Count > 0 ? "Nobody by that name" : "Nobody around");
            return;
        }
        var width = ImGui.GetContentRegionAvail().X;
        for (var i = 0; i < close.Count; i++)
            Person(i, close[i], width);
        if (close.Count > 0 && others.Count > 0)
            Divide("Everyone else", width);
        for (var i = 0; i < others.Count; i++)
            Person(close.Count + i, others[i], width);
    }

    private void Person(int i, Neighbours.Person p, float width)
    {
        var (t, c, h) = (plugin.Theme, plugin.Config, LineHeight);
        if (!Row(i, p.Name, p.World, width, h, "", out var from))
            return;
        var far = $"{p.Distance:0} y";
        var size = UI.Draw.Size(far, true);
        UI.Draw.Text(from + new Vector2(width - size.X - UI.Draw.Px(6), (h - size.Y) / 2), C(t.Dim), far, true);
        var x = width - UI.Draw.Size("000 y", true).X - UI.Draw.Px(4);
        void Mark(FontAwesomeIcon icon, uint colour)
        {
            x -= UI.Draw.Px(15);
            UI.Draw.Icon(icon, from + new Vector2(x + UI.Draw.Px(6), h / 2), C(colour), UI.Draw.Px(10));
        }
        if (c.Watchers && plugin.Watchers.IsLooking(p.Name, p.World))
            Mark(FontAwesomeIcon.Eye, t.Accent);
        if (c.SyncIcon && plugin.People.SyncedBy(p.Name, p.World) is { Length: > 0 } by)
        {
            x -= UI.Draw.Px(18);
            SyncLook.Draw(by, from + new Vector2(x + UI.Draw.Px(6), h / 2), UI.Draw.Px(10), C(t.Lightless), C(t.Link));
        }
        if (plugin.PairStats.IsFinder(p.Name, p.World))
            Mark(SyncLook.Finder, t.Lightless);
        if (c.FriendIcon && plugin.People.IsFriend(p.Name, p.World))
            Mark(FontAwesomeIcon.UserFriends, t.Colour(Convs.Party));
        if (c.CompanyIcon && plugin.People.IsCompany(p.Name, p.World))
            Mark(FontAwesomeIcon.Flag, t.Colour(Convs.Company));
        Moods(p.Name, p.World, from, h, ref x);
        NameArt.Text(
            from + new Vector2(UI.Draw.Px(6), UI.Draw.Px(2)),
            t.NamePaint(p.Name, t.Ink),
            UI.Draw.Fit(Names.Mask.Name(p.Name), x - UI.Draw.Px(10)),
            plugin.Window.Fade
        );
    }

    private void Moods(string who, string world, Vector2 from, float h, ref float x)
    {
        if (!plugin.Config.Moodles || plugin.Mutes.Has(who, world) || plugin.Moodles.Of(who, world) is not { Count: > 0 } all)
            return;
        var step = UI.Draw.Px(14);
        var room = x - UI.Draw.Px(12) - Math.Min(UI.Draw.Size(Names.Mask.Name(who)).X, x * 0.55f);
        var fits = Math.Max(1, (int)(room / step));
        var shown = all.Count > fits ? Math.Max(1, fits - 1) : all.Count;
        if (all.Count > shown)
        {
            var rest = $"+{all.Count - shown}";
            var plus = UI.Draw.Size(rest, true);
            x -= Math.Max(step, plus.X + UI.Draw.Px(2));
            UI.Draw.Text(from + new Vector2(x, (h - plus.Y) / 2), C(plugin.Theme.Dim), rest, true);
        }

        x -= shown * step;
        for (var n = 0; n < shown; n++)
            UI.Draw.GameIcon(
                all[n].Icon,
                from + new Vector2(x + (n * step), UI.Draw.Px(1)),
                new Vector2(step - UI.Draw.Px(1), h - UI.Draw.Px(2)),
                plugin.Window.Fade
            );
    }

    private void Say(string text)
    {
        UI.Draw.Text(ImGui.GetCursorScreenPos() + new Vector2(UI.Draw.Px(6), UI.Draw.Px(2)), C(plugin.Theme.Dim), text);
        ImGui.Dummy(new Vector2(1, LineHeight));
    }

    private bool Row(int i, string name, string world, float width, float h, string note, out Vector2 from, bool quiet = false)
    {
        ImGui.PushID(i);
        from = ImGui.GetCursorScreenPos();
        var click = ImGui.InvisibleButton(
            "who",
            new Vector2(width, h),
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight
        );
        var seen = ImGui.IsItemVisible();
        if (ImGui.IsItemHovered())
        {
            ImGui.GetWindowDrawList().AddRectFilled(from, from + new Vector2(width, h), C(plugin.Theme.Raise), UI.Draw.Px(5));
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            plugin.HoverFocus.Over(name, world);
            if (!quiet)
                plugin.PersonTip.Show(name, world, note, (OnLeft ? Drawn.At.X : Drawn.At.X + Drawn.Size.X, OnLeft, from.Y));
        }

        if (click && ImGui.GetIO().MouseReleased[1])
            plugin.Window.OpenGameMenu(name, world);
        else if (click)
            plugin.Window.OpenPlayer(name, world);
        ImGui.PopID();
        return seen;
    }

    private string Clock(DateTime at) => at.ToString(plugin.Config.Clock24 ? "HH:mm" : "h:mm");

    public static string Long(TimeSpan t) =>
        t.TotalSeconds < 1.5 ? "a moment"
        : t.TotalMinutes < 1 ? $"{t.TotalSeconds:0} seconds"
        : t.TotalMinutes < 2 ? "a minute"
        : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} minutes"
        : "over an hour";
}
