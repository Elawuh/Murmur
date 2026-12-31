using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class SideList
{
    private static readonly (PairSort, string)[] PairOrders =
    [
        (PairSort.Memory, "Memory"),
        (PairSort.Triangles, "Triangles"),
        (PairSort.Sound, "Last modded sound"),
        (PairSort.Distance, "Nearest"),
        (PairSort.Name, "Name"),
    ];

    private readonly Dictionary<(string Name, string World), float> far = [];

    private void PairTotal(Vector2 origin, float head)
    {
        var (t, c, x) = (plugin.Theme, plugin.Config, SortAt);
        using (var menu = SortMenu(origin, head))
            if (menu.Open)
                Sorts(ref c.PairSort, PairOrders);

        var total = plugin.PairStats.Total;
        var text = total == default || c.PairSort == PairSort.Sound ? "" : Amount(total);
        var size = UI.Draw.Size(text, true);
        SyncButtons(origin, head, x - (text.Length > 0 ? size.X + UI.Draw.Px(10) : 0));
        if (text.Length == 0)
            return;
        ImGui.SetCursorPos(origin + new Vector2(x - size.X - UI.Draw.Px(6), (head - size.Y) / 2));
        UI.Draw.Text(ImGui.GetCursorScreenPos(), C(t.Accent), text, true);
        ImGui.Dummy(size);
        if (ImGui.IsItemHovered())
            UI.Draw.Tip($"All pairs nearby\n{ModCost.Size(total.Memory)} of GPU memory, {ModCost.Count(total.Triangles)} triangles");
    }

    private void SyncButtons(Vector2 origin, float head, float end)
    {
        var (t, side, gap) = (plugin.Theme, UI.Draw.Px(20), UI.Draw.Px(4));
        var x = titled ? UI.Draw.Px(17) + UI.Draw.Size("Pairs").X : UI.Draw.Px(8);
        var all = plugin.People.Syncs.Select(n => (Name: n, Count: plugin.PairStats.CountIn(n))).ToList();
        float Wide(int count) => UI.Draw.Size(count.ToString(), true).X + gap;
        var numbers = x + all.Sum(s => side + Wide(s.Count)) <= end;
        foreach (var (name, count) in all)
        {
            var size = new Vector2(side + (numbers ? Wide(count) : 0), side);
            ImGui.SetCursorPos(origin + new Vector2(x, (head - side) / 2));
            var at = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("open" + name, size))
                plugin.PairStats.OpenWindow(name);
            var off = plugin.PairStats.Connected(name) == false;
            if (ImGui.IsItemHovered())
            {
                ImGui.GetWindowDrawList().AddRectFilled(at, at + size, C(t.Raise), side * 0.28f);
                UI.Draw.Tip(
                    $"Open {name}\n{(off ? "Not connected" : $"{count} {(count == 1 ? "pair" : "pairs")} nearby")}\nRight-click for options"
                );
            }
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            {
                everyShell = off || Names.Mask.On ? [] : plugin.PairStats.AllShells(name);
                ImGui.OpenPopup("sync" + name);
            }
            using (var menu = new Menu("sync" + name))
                if (menu.Open)
                    SyncMenu(name);
            var colour = C(name == SyncInside.Lightless ? t.Lightless : t.Link, off ? 0.5f : 1);
            UI.Draw.Icon(FontAwesomeIcon.Link, at + new Vector2(side / 2), colour, UI.Draw.Px(11));
            if (numbers)
            {
                var tall = UI.Draw.Size("0", true).Y;
                UI.Draw.Text(at + new Vector2(side - UI.Draw.Px(1), (side - tall) / 2), colour, count.ToString(), true);
            }
            x += size.X;
        }
    }

    // As it was when the menu was opened.
    private List<SyncShell> everyShell = [];

    private void SyncMenu(string name)
    {
        var (stats, all) = (plugin.PairStats, plugin.People.Syncs);
        var on = stats.Connected(name) == true;
        if (ImGui.MenuItem(on ? "Disconnect" : "Connect", "", false, !stats.Connecting(name)))
            stats.Connect(name, !on);
        if (all.Count > 1 && all.All(s => !stats.Connecting(s) && stats.Connected(s) == on))
            if (ImGui.MenuItem(on ? "Disconnect both" : "Connect both"))
                foreach (var s in all)
                    stats.Connect(s, !on);
        if (everyShell.Count == 0)
            return;
        using var menu = ImRaii.Menu("Pause syncshells");
        if (!menu)
            return;
        foreach (var s in everyShell)
            if (ImGui.MenuItem($"{s.Name}##{s.Id}", "", s.Paused))
                stats.Pause(s, !s.Paused);
    }

    private string Amount(ModCost c) => plugin.Config.PairSort == PairSort.Triangles ? ModCost.Count(c.Triangles) : ModCost.Size(c.Memory);

    private string Shown(PairStats.Pair p) =>
        p.Paused ? "paused"
        : plugin.Config.PairSort == PairSort.Sound ? p.Sound?.Ago(DateTime.UtcNow) ?? ""
        : plugin.Config.PairSort == PairSort.Distance
            ? far.TryGetValue((p.Name, p.World), out var yalms) ? $"{yalms:0} y"
                : ""
        : p.Cost is { } cost ? Amount(cost)
        : "...";

    private long Weight(PairStats.Pair p) =>
        plugin.Config.PairSort switch
        {
            PairSort.Sound => p.Sound?.Last.Ticks ?? -1,
            PairSort.Triangles => p.Cost?.Triangles ?? -1,
            _ => p.Cost?.Memory ?? -1,
        };

    // Also found by what Lightless and PlayerSync know them as, unless names are hidden.
    private IEnumerable<PairStats.Pair> Pairs() =>
        plugin.PairStats.All.Where(p =>
            Found(p.Name, Names.Person(p.Name, p.World)) || (!Names.Mask.On && p.Syncs.Any(s => Found(s.Id, s.NoteOn(p.Name))))
        );

    // Whoever is paused comes last.
    private List<PairStats.Pair> SortedPairs()
    {
        var by = plugin.Config.PairSort;
        far.Clear();
        if (by == PairSort.Distance)
            foreach (var p in plugin.Neighbours.All)
                far[(p.Name, p.World)] = p.Distance;
        var pairs = Pairs().OrderBy(p => p.Paused);
        pairs = by switch
        {
            PairSort.Name => pairs,
            PairSort.Distance => pairs.ThenBy(p => far.GetValueOrDefault((p.Name, p.World), float.MaxValue)),
            _ => pairs.ThenByDescending(Weight),
        };
        return [.. pairs.ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private void PairList()
    {
        var pairs = SortedPairs();
        var width = ImGui.GetContentRegionAvail().X;
        foreach (var note in plugin.PairStats.Notes)
            Say(UI.Draw.Fit(note, width - UI.Draw.Px(10)));
        if (pairs.Count == 0)
            Say(plugin.PairStats.All.Count > 0 ? "Nobody by that name" : "No pairs nearby");
        var most = plugin.Config.PairSort is PairSort.Sound or PairSort.Distance || pairs.Count == 0 ? 0 : pairs.Max(Weight);
        for (var i = 0; i < pairs.Count; i++)
            PairRow(i, pairs[i], width, most > 0 ? Math.Max(0, Weight(pairs[i])) / (float)most : 0);

        foreach (var line in plugin.PairStats.Doubles)
            Say(UI.Draw.Fit(line, width - UI.Draw.Px(10)));

        var paused = PausedOnes();
        if (paused.Count > 0)
            Divide($"Paused ({paused.Count})", width);
        var some = Shown(paused.Count);
        for (var i = 0; i < some; i++)
            PausedRow(4000 + i, paused[i], width);
        if (some < paused.Count)
            MoreRow(paused.Count - some, width);

        var mine = OwnShells();
        if (mine.Count > 0)
            Divide("Your syncshells", width);
        for (var i = 0; i < mine.Count; i++)
            OwnShellRow(3000 + i, mine[i], width);

        var finders = Finders();
        if (finders.Count > 0)
            Divide("Lightfinder", width);
        for (var i = 0; i < finders.Count; i++)
            FinderRow(1000 + i, finders[i], width);
        var shells = OpenShells();
        if (shells.Count > 0)
            Divide("Open syncshells", width);
        for (var i = 0; i < shells.Count; i++)
            ShellRow(2000 + i, shells[i], width);
    }

    private List<Finder> Finders() =>
        plugin.PairStats.Nearby.Finders.Where(f => Found(f.Name) && plugin.PairStats.Of(f.Name, f.World) is null).ToList();

    private List<OpenShell> OpenShells() => [.. plugin.PairStats.Nearby.Shells.Where(s => Found(s.Name))];

    private IReadOnlyList<SyncShell> OwnShells() => Names.Mask.On ? [] : [.. plugin.PairStats.Shells.Where(s => Found(s.Name))];

    private IReadOnlyList<PairStats.Absent> PausedOnes() =>
        Names.Mask.On ? [] : [.. plugin.PairStats.Paused.Where(p => Found(p.Name, Names.Person(p.Name, p.World), p.Sync.Id, p.Sync.Note))];

    private const int FewPaused = 5;
    private bool everyPaused;

    private int Shown(int paused) => everyPaused || Word.Length > 0 || paused <= FewPaused + 1 ? paused : FewPaused;

    private void MoreRow(int more, float width)
    {
        var (t, h, from) = (plugin.Theme, LineHeight, ImGui.GetCursorScreenPos());
        everyPaused |= ImGui.InvisibleButton("morepaused", new Vector2(width, h));
        var hover = ImGui.IsItemHovered();
        if (hover)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        UI.Draw.Text(new Vector2(from.X + UI.Draw.Px(21), UI.Draw.Top(from.Y + (h / 2))), C(hover ? t.Ink : t.Dim), $"Show {more} more");
    }

    private float PairListHeight()
    {
        var paused = PausedOnes().Count;
        var some = Shown(paused);
        var away = (paused > 0 ? Divider : 0) + ((some + (some < paused ? 1 : 0)) * LineHeight);
        var (finders, shells, mine) = (Finders().Count, OpenShells().Count, OwnShells().Count);
        var pairs = Pairs().ToList();
        return (
                ((pairs.Count == 0 ? 1 : 0) + finders + shells + mine + plugin.PairStats.Notes.Count + plugin.PairStats.Doubles.Count)
                * LineHeight
            )
            + pairs.Sum(PairHeight)
            + away
            + (mine > 0 ? Divider : 0)
            + (finders > 0 ? Divider : 0)
            + (shells > 0 ? Divider : 0);
    }

    private bool ShowsIds(PairStats.Pair p) => plugin.Config.PairIds && !Names.Mask.On && p.Syncs.Count > 0;

    private float PairHeight(PairStats.Pair p) => LineHeight + (ShowsIds(p) ? UI.Draw.Size("0", true).Y : 0);

    // Each ID in the colour of its plugin, then what you wrote about them.
    private void Ids(PairStats.Pair p, Vector2 at, float width, float faded)
    {
        var t = plugin.Theme;
        var parts = p
            .Syncs.Select(s =>
                (Text: s.Id, Colour: Theme.Alpha(s.Plugin == SyncInside.Lightless ? t.Lightless : t.Link, s.Paused && !p.Paused ? 0.5f : 1))
            )
            .Concat(p.Syncs.Select(s => s.NoteOn(p.Name)).Where(n => n.Length > 0).Distinct().Select(n => (n, t.Dim)));
        foreach (var (text, colour) in parts)
        {
            var fits = UI.Draw.Fit(text, width, true);
            UI.Draw.Text(at, C(colour, faded), fits, true);
            var used = UI.Draw.Size(fits, true).X + UI.Draw.Px(7);
            at.X += used;
            width -= used;
            if (width < UI.Draw.Px(16))
                return;
        }
    }

    private void FinderRow(int i, Finder f, float width)
    {
        var (t, h, side) = (plugin.Theme, LineHeight, UI.Draw.Px(20));
        var top = ImGui.GetCursorPos();
        var hover = false;
        var over = Pointed(width, h);
        if (over)
        {
            ImGui.SetCursorPos(top + new Vector2(width - side, 0));
            if (ImGui.InvisibleButton($"finder{i}", new Vector2(side, h)))
                plugin.PairStats.OpenProfile(f);
            hover = ImGui.IsItemHovered();
            if (hover)
                UI.Draw.Tip("Open profile");
            ImGui.SetCursorPos(top);
        }

        if (!Row(i, f.Name, f.World, width, h, "", out var from, hover))
            return;
        if (over)
            UI.Draw.Icon(FontAwesomeIcon.IdCard, from + new Vector2(width - (side / 2), h / 2), C(hover ? t.Ink : t.Dim), UI.Draw.Px(11));
        UI.Draw.Icon(SyncLook.Finder, from + new Vector2(UI.Draw.Px(11), h / 2), C(t.Lightless), UI.Draw.Px(10));
        NameArt.Text(
            new Vector2(from.X + UI.Draw.Px(21), UI.Draw.Top(from.Y + (h / 2))),
            t.NamePaint(f.Name, t.Ink),
            UI.Draw.Fit(Names.Person(f.Name, f.World), width - UI.Draw.Px(21) - side),
            fade
        );
    }

    private void PausedRow(int i, PairStats.Absent p, float width)
    {
        var (t, h) = (plugin.Theme, LineHeight);
        var x = PauseLine(
            i,
            p.Sync.Plugin,
            true,
            SyncLook.Icon(p.Sync.Kind),
            "Resume",
            () => WhoIs(p),
            width,
            out var from,
            out var clicked
        );
        if (clicked)
            plugin.PairStats.Pause(p.Sync, false);
        var (at, room) = (new Vector2(from.X + UI.Draw.Px(21), UI.Draw.Top(from.Y + (h / 2))), x - UI.Draw.Px(25));
        if (p.Name.Length > 0)
            NameArt.Text(at, t.NamePaint(p.Name, t.Ink), UI.Draw.Fit(Names.Person(p.Name, p.World), room), 0.5f * fade);
        else
            UI.Draw.Text(at, C(t.Ink, 0.5f), UI.Draw.Fit(p.Sync.Label, room));
    }

    private void WhoIs(PairStats.Absent p)
    {
        var t = plugin.Theme;
        if (p.Name.Length > 0)
            UI.Draw.Words(Names.Person(p.Name, p.World), t.NameColour(p.Name));
        if (p.Sync.NoteOn(p.Name).Length > 0)
            UI.Draw.Words(p.Sync.NoteOn(p.Name), t.Ink);
        UI.Draw.Words($"{p.Sync.Plugin}: {p.Sync.Id}", t.Dim);
    }

    // A line with a button at its end that pauses or resumes. Gives where what stands before the plugin's icon ends.
    private float PauseLine(
        int i,
        string sync,
        bool paused,
        FontAwesomeIcon icon,
        string tip,
        Action about,
        float width,
        out Vector2 from,
        out bool clicked
    )
    {
        var (t, h, side, faded) = (plugin.Theme, LineHeight, UI.Draw.Px(20), paused ? 0.5f : 1);
        var top = ImGui.GetCursorPos();
        from = ImGui.GetCursorScreenPos();
        var over = Pointed(width, h);
        if (over)
            ImGui.GetWindowDrawList().AddRectFilled(from, from + new Vector2(width, h), C(t.Raise), UI.Draw.Px(5));
        ImGui.SetCursorPos(top + new Vector2(width - side, 0));
        clicked = ImGui.InvisibleButton($"own{i}", new Vector2(side, h));
        var hover = ImGui.IsItemHovered();
        ImGui.SetCursorPos(top);

        ImGui.Dummy(new Vector2(width, h));
        if (hover)
            UI.Draw.Tip(tip);
        else if (over)
            UI.Draw.Tip("", about);

        UI.Draw.Icon(icon, from + new Vector2(UI.Draw.Px(11), h / 2), C(t.Dim, faded), UI.Draw.Px(9));
        UI.Draw.Icon(
            paused ? FontAwesomeIcon.Play : FontAwesomeIcon.Pause,
            from + new Vector2(width - (side / 2), h / 2),
            C(hover ? t.Ink : t.Dim),
            UI.Draw.Px(11)
        );
        var x = width - side - UI.Draw.Px(16);
        SyncLook.Draw(sync, from + new Vector2(x + UI.Draw.Px(8), h / 2), UI.Draw.Px(10), C(t.Lightless, faded), C(t.Link, faded));
        return x;
    }

    private void OwnShellRow(int i, SyncShell s, float width)
    {
        var (t, h, faded) = (plugin.Theme, LineHeight, s.Paused ? 0.5f : 1);
        var tip = s.Paused ? "Resume this syncshell" : "Pause this syncshell";
        var x = PauseLine(i, s.Plugin, s.Paused, FontAwesomeIcon.Users, tip, () => WhoOf(s), width, out var from, out var clicked);
        if (clicked)
            plugin.PairStats.Pause(s, !s.Paused);

        var state = s.Paused ? "paused" : $"{s.Here} here";
        var size = UI.Draw.Size(state, true);
        x -= size.X + UI.Draw.Px(4);
        UI.Draw.Text(new Vector2(from.X + x, UI.Draw.Top(from.Y + (h / 2), true)), C(t.Dim), state, true);
        UI.Draw.Text(
            new Vector2(from.X + UI.Draw.Px(21), UI.Draw.Top(from.Y + (h / 2))),
            C(t.Ink, faded),
            UI.Draw.Fit(s.Name, x - UI.Draw.Px(25))
        );
    }

    private void WhoOf(SyncShell s)
    {
        const int Most = 10;
        var t = plugin.Theme;
        UI.Draw.Words(s.Name, t.Ink);
        UI.Draw.Words(s.Plugin, t.Dim);
        var who = plugin.PairStats.All.Where(p => p.Syncs.Any(x => x.Plugin == s.Plugin && x.ShellIds.Contains(s.Id))).ToList();
        foreach (var p in who.Take(Most))
            UI.Draw.Words(Names.Person(p.Name, p.World), t.NameColour(p.Name));
        if (who.Count > Most)
            UI.Draw.Words($"And {who.Count - Most} more", t.Dim);
    }

    private void ShellRow(int i, OpenShell s, float width)
    {
        var (t, h) = (plugin.Theme, LineHeight);
        var from = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton($"shell{i}", new Vector2(width, h)))
            plugin.PairStats.OpenShells(s.Plugin);
        if (ImGui.IsItemHovered())
        {
            ImGui.GetWindowDrawList().AddRectFilled(from, from + new Vector2(width, h), C(t.Raise), UI.Draw.Px(5));
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var by =
                s.By.Length > 0 ? $"\nShared by {Names.Mask.Name(s.By)}"
                : s.Members > 0 ? $"\n{s.Members} members"
                : "";
            UI.Draw.Tip($"{s.Name}{by}\n{(s.Joined ? "You're in this one" : $"Click to open {s.Plugin} and join")}");
        }

        UI.Draw.Icon(FontAwesomeIcon.Users, from + new Vector2(UI.Draw.Px(11), h / 2), C(t.Dim), UI.Draw.Px(9));
        var x = width - UI.Draw.Px(18);
        SyncLook.Draw(s.Plugin, from + new Vector2(x + UI.Draw.Px(8), h / 2), UI.Draw.Px(10), C(t.Lightless), C(t.Link));
        if (s.Joined)
        {
            var size = UI.Draw.Size("joined", true);
            x -= size.X + UI.Draw.Px(4);
            UI.Draw.Text(new Vector2(from.X + x, UI.Draw.Top(from.Y + (h / 2), true)), C(t.Dim), "joined", true);
        }
        UI.Draw.Text(
            from + new Vector2(UI.Draw.Px(21), UI.Draw.Px(2)),
            C(s.Joined ? t.Dim : t.Ink),
            UI.Draw.Fit(s.Name, x - UI.Draw.Px(25))
        );
    }

    private void PairRow(int i, PairStats.Pair p, float width, float share)
    {
        var (t, h, tall, faded) = (plugin.Theme, LineHeight, PairHeight(p), p.Paused ? 0.5f : 1);
        var top = ImGui.GetCursorPos();
        // The buttons come first, or the row would take their clicks.
        var buttons = Pointed(width, tall) ? PairButtons(i, p, top, width) : [];
        ImGui.SetCursorPos(top);
        if (!Row(i, p.Name, p.World, width, tall, "", out var from, buttons.Exists(b => b.Hover)))
            return;
        if (share > 0.01f)
            ImGui
                .GetWindowDrawList()
                .AddRectFilled(
                    from + new Vector2(0, UI.Draw.Px(1)),
                    from + new Vector2(width * share, tall - UI.Draw.Px(1)),
                    C(t.Accent, 0.2f),
                    UI.Draw.Px(4)
                );

        var x = width;
        foreach (var b in buttons)
        {
            var (centre, colour) = (from + new Vector2(b.X, h / 2), C(b.Hover ? t.Ink : t.Dim));
            if (b.Part == PairParts.None)
                UI.Draw.Icon(b.Icon, centre, colour, UI.Draw.Px(11));
            else
                SyncLook.Part(b.Part, p.Off.HasFlag(b.Part), centre, UI.Draw.Px(10), colour);
            x = b.X - (RowButton.Side / 2);
        }

        if (buttons.Count == 0)
        {
            var text = Shown(p);
            var size = UI.Draw.Size(text, true);
            UI.Draw.Text(new Vector2(from.X + width - size.X - UI.Draw.Px(6), UI.Draw.Top(from.Y + (h / 2), true)), C(t.Dim), text, true);
            x -= Math.Max(size.X, UI.Draw.Size("000 MB", true).X) + UI.Draw.Px(8);
        }

        if (!buttons.Exists(b => b.Part != PairParts.None))
        {
            var by =
                p.Syncs.Count > 0
                    ? string.Concat(p.Syncs.Where(s => p.Paused || !s.Paused).Select(s => s.Plugin))
                    : plugin.People.SyncedBy(p.Name, p.World);
            x -= UI.Draw.Px(18);
            SyncLook.Draw(by, from + new Vector2(x + UI.Draw.Px(8), h / 2), UI.Draw.Px(10), C(t.Lightless, faded), C(t.Link, faded));
            if (!p.Paused)
                x = PartMarks(p, from, x);
        }

        var start = UI.Draw.Px(6);
        if (p.Kind is { } kind)
        {
            UI.Draw.Icon(SyncLook.Icon(kind), from + new Vector2(UI.Draw.Px(11), h / 2), C(t.Dim), UI.Draw.Px(9));
            start = UI.Draw.Px(21);
        }

        NameArt.Text(
            new Vector2(from.X + start, UI.Draw.Top(from.Y + (h / 2))),
            t.NamePaint(p.Name, t.Ink),
            UI.Draw.Fit(Names.Person(p.Name, p.World), x - start - UI.Draw.Px(4)),
            faded * fade
        );
        if (ShowsIds(p))
            Ids(p, from + new Vector2(start, h - UI.Draw.Px(2)), width - start - UI.Draw.Px(6), faded);
    }

    private static bool Pointed(float width, float height)
    {
        var at = ImGui.GetCursorScreenPos();
        return ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)
            && ImGui.IsMouseHoveringRect(at, at + new Vector2(width, height));
    }

    // From right to left. They are drawn later, on top of the row.
    private List<RowButton> PairButtons(int i, PairStats.Pair p, Vector2 top, float width)
    {
        var all = new List<RowButton>();
        // One of each, also for someone in both plugins. Their menu has them apart.
        var both = p.Syncs.Count > 1 ? " in both" : "";
        if (
            p.Syncs.Count > 0
            && Button("pause", p.Paused ? FontAwesomeIcon.Play : FontAwesomeIcon.Pause, p.Paused ? "Resume" : "Pause" + both)
        )
            plugin.PairStats.Pause(p, !p.Paused);
        var profiles = p.Syncs.Where(s => s.HasProfile).ToList();
        if (
            (plugin.PreferredSync.MainOf(profiles) ?? profiles.FirstOrDefault()) is { } card
            && Button("card", FontAwesomeIcon.IdCard, p.Syncs.Count > 1 ? $"Open {card.Plugin} profile" : "Open profile")
        )
            plugin.PairStats.OpenProfile(card);

        if (!p.Paused && p.Syncs.Count > 0)
            foreach (var part in SyncPair.Parts.Reverse())
            {
                var tip = $"Turn {(p.Off.HasFlag(part) ? "on" : "off")} their {SyncPair.NameOf(part)}";
                if (Button(part.ToString(), SyncLook.Icon(part), tip, part))
                    plugin.PairStats.Switch(p, part);
            }

        return all;

        bool Button(string id, FontAwesomeIcon icon, string tip, PairParts part = PairParts.None)
        {
            var (side, x) = (RowButton.Side, width - (RowButton.Side * (all.Count + 1)));
            ImGui.SetCursorPos(top + new Vector2(x, 0));
            var hit = ImGui.InvisibleButton($"{id}{i}", new Vector2(side, LineHeight));
            var hover = ImGui.IsItemHovered();
            if (hover)
                UI.Draw.Tip(tip);
            all.Add(new RowButton(icon, x + (side / 2), hover, part));
            return hit;
        }
    }

    private float PartMarks(PairStats.Pair p, Vector2 from, float x)
    {
        foreach (var part in SyncPair.Parts.Reverse())
        {
            var off = p.Off.HasFlag(part);
            var (heard, minutes) = part switch
            {
                PairParts.Animations => (p.Animation, 1),
                PairParts.Vfx => (p.Vfx, 1),
                _ => (p.Sound, 5),
            };
            var strength = heard?.Strength(DateTime.UtcNow, minutes) ?? 0;
            if (!off && strength <= 0)
                continue;
            x -= UI.Draw.Px(15);
            var colour = off ? C(plugin.Theme.Dim, 0.7f) : C(plugin.Theme.Good, Math.Max(0.3f, strength));
            SyncLook.Part(part, off, from + new Vector2(x + UI.Draw.Px(7), LineHeight / 2), UI.Draw.Px(10), colour);
        }

        return x;
    }

    private readonly record struct RowButton(FontAwesomeIcon Icon, float X, bool Hover, PairParts Part)
    {
        public static float Side => UI.Draw.Px(17);
    }
}
