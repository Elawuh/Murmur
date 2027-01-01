using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

// What a side tab opens, also in a popout.
public sealed partial class SideList(Plugin plugin)
{
    private readonly List<Neighbours.Person> close = [],
        others = [];
    private string find = "";
    private bool finding,
        startFind,
        titled;
    private float panel,
        fade = 1;
    private (float X, bool Left) edge;

    private static float Head => UI.Draw.Px(28);

    private static float LineHeight => ImGui.GetTextLineHeight() + UI.Draw.Px(4);

    private static float Divider => UI.Draw.Px(20);

    public static string Title(string id) =>
        id switch
        {
            Convs.Looking => "Looking at you",
            Convs.Pairs => "Pairs",
            Convs.Online => "Online",
            _ => "Around you",
        };

    public static FontAwesomeIcon Icon(string id) =>
        id switch
        {
            Convs.Looking => FontAwesomeIcon.Eye,
            Convs.Pairs => FontAwesomeIcon.Link,
            Convs.Online => FontAwesomeIcon.AddressBook,
            _ => FontAwesomeIcon.Users,
        };

    public static int Count(Plugin plugin, string id) =>
        id switch
        {
            Convs.Looking => plugin.Watchers.Count,
            Convs.Pairs => plugin.PairStats.Count,
            Convs.Online => 0,
            _ => plugin.Neighbours.Count,
        };

    public static string CountText(Plugin plugin, string id) =>
        (id, Count(plugin, id)) switch
        {
            (Convs.Looking, 0) => "Nobody is looking at you",
            (Convs.Looking, var n) => $"{n} looking at you",
            (Convs.Online, _) => "Who's online",
            (Convs.Pairs, 1) => "1 sync pair nearby",
            (Convs.Pairs, var n) => $"{n} sync pairs nearby",
            (_, 1) => "1 player around you",
            (_, var n) => $"{n} players around you",
        };

    public void StopFinding() => finding = false;

    public float Height(string id)
    {
        if (id == Convs.Around)
            Sort();
        return Head + ListHeight(id) + UI.Draw.Px(6);
    }

    private float ListHeight(string id)
    {
        if (id == Convs.Around)
            return (Math.Max(1, close.Count + others.Count) * LineHeight) + (close.Count > 0 && others.Count > 0 ? Divider : 0);
        if (id == Convs.Pairs)
            return PairListHeight();
        if (id == Convs.Online)
            return OnlineHeight();
        var (all, now) = (plugin.Watchers.All.Count, plugin.Watchers.Count);
        return ((all + (now == 0 ? 1 : 0)) * LineHeight) + (all > now ? Divider : 0);
    }

    private uint C(uint colour, float alpha = 1) => Theme.Alpha(colour, alpha * fade);

    // Without a title the tab above it already says what it is. The edge is where a card about someone goes.
    public void Draw(string id, Vector2 origin, Vector2 size, float alpha, (float X, bool Left) beside, bool title)
    {
        using var _ = plugin.Cost.Of(Part.SideTabs);
        (panel, fade, edge, titled) = (size.X, alpha, beside, title);
        if (id == Convs.Around)
            Sort();
        var t = plugin.Theme;
        var (pad, head) = (UI.Draw.Px(6), Head);
        ImGui.SetCursorPos(origin);
        var line = ImGui.GetCursorScreenPos() + new Vector2(UI.Draw.Px(12), (head - ImGui.GetTextLineHeight()) / 2);
        var side = UI.Draw.Px(20);
        var looking = finding && id != Convs.Looking;
        if (title && !looking)
            UI.Draw.Text(
                line,
                C(t.Ink),
                UI.Draw.Fit(
                    Title(id),
                    (
                        id == Convs.Looking ? panel - side
                        : id == Convs.Online ? OfflineAt
                        : SortAt
                    ) - UI.Draw.Px(16)
                )
            );
        else if (!title && id != Convs.Pairs && !looking)
            UI.Draw.Text(
                line,
                C(t.Dim),
                UI.Draw.Fit(
                    CountText(plugin, id),
                    panel
                        - (
                            side
                            * (
                                id == Convs.Looking ? 1
                                : id == Convs.Online ? 3
                                : 2
                            )
                        )
                        - UI.Draw.Px(26)
                )
            );
        if (id == Convs.Around)
            Finder(origin, head, "Find someone", AroundMenu);
        if (id == Convs.Pairs)
            Finder(origin, head, "Find a pair", PairTotal);
        if (id == Convs.Online)
            Finder(origin, head, "Find someone", OnlineHead);
        if (id == Convs.Looking && plugin.Watchers.All.Count > plugin.Watchers.Count)
        {
            ImGui.SetCursorPos(origin + new Vector2(panel - side - UI.Draw.Px(7), (head - side) / 2));
            if (UI.Draw.IconButton("clear", FontAwesomeIcon.Broom, "Clear the log", side, UI.Draw.Px(11), t.Dim, t.Raise, fade))
                plugin.Watchers.Clear();
        }

        ImGui.SetCursorPos(origin + new Vector2(pad, head));
        using var list = ImRaii.Child(
            id,
            Vector2.Max(new Vector2(panel - (pad * 2), size.Y - head - pad), Vector2.One),
            false,
            ImGuiWindowFlags.NoBackground
        );
        if (!list)
            return;
        if (id == Convs.Looking)
            Watching();
        else if (id == Convs.Pairs)
            PairList();
        else if (id == Convs.Online)
            WhoIsOnline();
        else
            Around();
    }

    // The search, or what else is there while nobody is looked for.
    private void Finder(Vector2 origin, float head, string what, Action<Vector2, float> rest)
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
            ImGui.InputTextWithHint("##find", what, ref find, 40);
            if (ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Escape))
                finding = false;
        }
        else
            rest(origin, head);

        ImGui.SetCursorPos(origin + new Vector2(panel - side - UI.Draw.Px(7), (head - side) / 2));
        if (
            !UI.Draw.IconButton(
                "find",
                finding ? FontAwesomeIcon.Times : FontAwesomeIcon.Search,
                finding ? "Close" : what,
                side,
                UI.Draw.Px(11),
                t.Dim,
                t.Raise,
                fade
            )
        )
            return;
        (finding, startFind, find) = (!finding, !finding, "");
    }

    private static readonly (AroundSort, string)[] Orders =
    [
        (AroundSort.Distance, "Nearest"),
        (AroundSort.Newest, "Newest"),
        (AroundSort.Name, "Name"),
    ];

    private void AroundMenu(Vector2 origin, float head)
    {
        var c = plugin.Config;
        using var menu = SortMenu(origin, head);
        if (!menu.Open)
            return;
        Sorts(ref c.AroundSort, Orders);
        ImGui.Separator();
        if (!ImGui.MenuItem("Friends and pairs first", "", c.FriendsFirst))
            return;
        c.FriendsFirst = !c.FriendsFirst;
        plugin.SavePlaces();
    }

    // To the left of the search.
    private float SortAt => panel - UI.Draw.Px(47);

    private Menu SortMenu(Vector2 origin, float head)
    {
        var (t, side) = (plugin.Theme, UI.Draw.Px(20));
        ImGui.SetCursorPos(origin + new Vector2(SortAt, (head - side) / 2));
        if (UI.Draw.IconButton("sort", FontAwesomeIcon.SortAmountDown, "Sort", side, UI.Draw.Px(11), t.Dim, t.Raise, fade))
            ImGui.OpenPopup("sorting");
        return new Menu("sorting");
    }

    private void Sorts<T>(ref T now, (T, string)[] all)
        where T : struct, Enum
    {
        foreach (var (by, name) in all)
            if (ImGui.MenuItem(name, "", now.Equals(by)))
            {
                now = by;
                plugin.SavePlaces();
            }
    }

    // The list around it has no room between its lines, but a menu does.
    private readonly ref struct Menu
    {
        private readonly ImRaii.StyleDisposable style;

        public readonly bool Open;

        public Menu(string id)
        {
            style = ImRaii
                .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(8)))
                .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)));
            Open = ImGui.BeginPopup(id);
        }

        public void Dispose()
        {
            if (Open)
            {
                Screens.KeepMenu();
                ImGui.EndPopup();
            }

            style.Dispose();
        }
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
                UI.Draw.Text(
                    new Vector2(from.X + width - size.X - UI.Draw.Px(6), UI.Draw.Top(from.Y + (h / 2), true)),
                    C(t.Dim),
                    when,
                    true
                );
                end = size.X + UI.Draw.Px(12);
            }

            var x = width - end;
            Moods(w.Name, w.World, from, h, ref x);
            NameArt.Text(
                new Vector2(from.X + UI.Draw.Px(6), UI.Draw.Top(from.Y + (h / 2))),
                t.NamePaint(w.Name, t.Ink),
                UI.Draw.Fit(Names.Person(w.Name, w.World), x - UI.Draw.Px(8)),
                (w.Now ? 1 : 0.7f) * fade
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

    private string Word => finding ? find.Trim() : "";

    private bool Found(params ReadOnlySpan<string> texts)
    {
        var word = Word;
        if (word.Length == 0)
            return true;
        foreach (var text in texts)
            if (text.Contains(word, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private void Sort()
    {
        close.Clear();
        others.Clear();
        foreach (var p in plugin.Neighbours.Sorted(plugin.Config.AroundSort))
        {
            if (!Found(p.Name, Names.Person(p.Name, p.World)))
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
        var status = StatusLook.Of(p.Is, p.States, c);
        if (!Row(i, p.Name, p.World, width, h, "", out var from, doing: status))
            return;
        var far = $"{p.Distance:0} y";
        var size = UI.Draw.Size(far, true);
        UI.Draw.Text(new Vector2(from.X + width - size.X - UI.Draw.Px(6), UI.Draw.Top(from.Y + (h / 2), true)), C(t.Dim), far, true);
        var x = width - UI.Draw.Size("000 y", true).X - UI.Draw.Px(4);
        void Mark(FontAwesomeIcon icon, uint colour)
        {
            x -= UI.Draw.Px(15);
            UI.Draw.Icon(icon, from + new Vector2(x + UI.Draw.Px(6), h / 2), C(colour), UI.Draw.Px(10));
        }
        if (c.Watchers && plugin.Watchers.IsLooking(p.Name, p.World))
            Mark(FontAwesomeIcon.Eye, t.Accent);
        for (var n = status.Count - 1; n >= 0; n--)
        {
            x -= UI.Draw.Px(18);
            StatusLook.Draw(plugin.EmojiArt, status[n], from + new Vector2(x + UI.Draw.Px(6), h / 2), UI.Draw.Px(15), fade);
        }
        if (c.ListSync && plugin.People.SyncedBy(p.Name, p.World) is { Length: > 0 } by)
        {
            x -= UI.Draw.Px(18);
            SyncLook.Draw(by, from + new Vector2(x + UI.Draw.Px(6), h / 2), UI.Draw.Px(10), C(t.Lightless), C(t.Link));
        }
        if (c.ListFinder && plugin.PairStats.IsFinder(p.Name, p.World))
            Mark(SyncLook.Finder, t.Lightless);
        if (c.ListFriend && plugin.People.IsFriend(p.Name, p.World))
            Mark(FontAwesomeIcon.UserFriends, t.Colour(Convs.Party));
        if (c.ListCompany && plugin.People.IsCompany(p.Name, p.World))
            Mark(FontAwesomeIcon.Flag, t.Colour(Convs.Company));
        Moods(p.Name, p.World, from, h, ref x);
        NameArt.Text(
            new Vector2(from.X + UI.Draw.Px(6), UI.Draw.Top(from.Y + (h / 2))),
            t.NamePaint(p.Name, t.Ink),
            UI.Draw.Fit(Names.Person(p.Name, p.World), x - UI.Draw.Px(10)),
            fade
        );
    }

    private void Moods(string who, string world, Vector2 from, float h, ref float x)
    {
        if (!plugin.Config.Moodles || plugin.Mutes.Has(who, world) || plugin.Moodles.Of(who, world) is not { Count: > 0 } all)
            return;
        var step = UI.Draw.Px(14);
        var room = x - UI.Draw.Px(12) - Math.Min(UI.Draw.Size(Names.Person(who, world)).X, x * 0.55f);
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
                fade
            );
    }

    private void Say(string text)
    {
        UI.Draw.Text(ImGui.GetCursorScreenPos() + new Vector2(UI.Draw.Px(6), UI.Draw.Px(2)), C(plugin.Theme.Dim), text);
        ImGui.Dummy(new Vector2(1, LineHeight));
    }

    private bool Row(
        int i,
        string name,
        string world,
        float width,
        float h,
        string note,
        out Vector2 from,
        bool quiet = false,
        List<uint>? doing = null
    )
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
                plugin.PersonTip.Show(name, world, note, (edge.X, edge.Left, from.Y), doing);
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
