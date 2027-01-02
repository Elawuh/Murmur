using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

public sealed class Panels(Plugin plugin, WindowSystem system)
{
    private const int MostWindows = 6;

    private readonly Dictionary<string, Panel> all = [];
    private readonly Dictionary<string, PanelWindow> windows = [];
    private readonly Dictionary<string, SpeechWindow> speech = [];
    private readonly Layers layers = new(plugin);
    private Press? press;
    private bool later;
    private readonly Dictionary<string, (Vector2 From, Vector2 To)> spots = [];

    public string Moving { get; private set; } = "";

    public (string Dock, DockPart Leaf, DockSide Side)? Over { get; private set; }

    // A locked one that something is held over.
    public string Barred { get; private set; } = "";

    // Over the main window. Letting go in the middle puts it back there, on a side docks it to that side.
    public DockSide? OverMain { get; private set; }

    public IReadOnlyDictionary<string, Panel> All => all;

    public static float Gap => UI.Draw.Px(5);

    public static float Head => UI.Draw.Px(26);

    private bool Ready => plugin.Config.Shown && ChatWindow.GameReady;

    public (string Dock, Vector2? At)? Pick { get; set; }

    public bool Visible(string conv) =>
        all.ContainsKey(conv)
        && !(plugin.HidesTells && Convs.IsTell(conv))
        && (conv != Convs.Pinned || plugin.Store.Get(conv).Count > 0)
        && (!Convs.IsSide(conv) || plugin.Side.Has(conv[Convs.Side.Length..]));

    public bool Showing(string conv) => all.GetValueOrDefault(conv) is { Showing: true };

    // The button of the popout with it, while it is minimised to one.
    public (Vector2 At, Vector2 Size)? ButtonWith(string conv) => WindowOf(conv) is { Dock.Small: true } w ? (w.At, w.DrawnSize) : null;

    public void Stir(string conv) => WindowOf(conv)?.Stir();

    public Panel? For(string conv) => Ready && Visible(conv) ? all[conv] : null;

    public void OnReceived(ChatMessage m)
    {
        foreach (var (id, p) in all)
        {
            p.OnReceived(m);
            if (plugin.Store.Covers(id, m.Conv, m.Kind))
                WindowOf(id)?.Stir();
            if (id == m.Conv && Convs.IsTell(id) && !m.Mine && !m.Quiet && WindowOf(id) is { } w)
                layers.Raise(w);
        }
    }

    public bool At(Vector2 spot, PanelWindow besides) =>
        windows.Values.Any(w => w != besides && w.DrawnSize.X >= 1 && Vector2.Distance(w.At, spot) < UI.Draw.Px(12));

    private PanelWindow? WindowOf(string conv)
    {
        foreach (var w in windows.Values)
            if (w.Dock.Find(conv) is not null)
                return w;
        return null;
    }

    // Out of sight until something is said there, which counts as seen then.
    public bool Faded(string conv) => WindowOf(conv) is { Gone: true, Up: true } w && w.Dock.Find(conv)!.Open == conv;

    public bool Minimised(string conv) =>
        plugin.Config.Docks.Exists(d =>
            (d.Small || (d.Beside != DockSide.Middle && (d.Folded || plugin.Window.Tucked))) && d.Find(conv) is not null
        );

    // The popout with it that is only a button right now.
    public string? SmallWith(ChatMessage m) =>
        plugin
            .Config.Docks.Find(d =>
                d.Small && d.Beside == DockSide.Middle && d.Tabs().Any(t => Visible(t) && plugin.Store.Covers(t, m.Conv, m.Kind))
            )
            ?.Id;

    // Where was typed last. The main window has no name here.
    public string? TypedIn { get; set; }

    // False for the main window, or for a popout that is gone.
    public bool TypeAgain()
    {
        if (TypedIn is not { } conv || For(conv) is not { Typing: true } p)
            return false;
        plugin.Summon();
        Raise(conv);
        p.Input.Focus();
        return true;
    }

    public bool Raise(string conv)
    {
        if (For(conv) is null || plugin.Config.Docks.Find(d => d.Find(conv) is not null) is not { } dock)
            return false;
        dock.Find(conv)!.Open = conv;
        if (dock.Beside != DockSide.Middle && plugin.Window.Tucked)
            plugin.Window.Untuck();
        if (windows.TryGetValue(dock.Id, out var w))
        {
            w.Restore();
            w.Fold(false);
            w.Stir();
            w.BringToFront();
        }
        return true;
    }

    public void Sync()
    {
        var c = plugin.Config;
        foreach (var id in all.Keys.Except(c.Popouts).ToList())
        {
            foreach (var (prefix, s) in all[id].Input.Export())
                plugin.Window.Input.Give(prefix, s);
            all.Remove(id);
        }

        foreach (var id in c.Popouts.Where(id => !all.ContainsKey(id)).Distinct().ToList())
        {
            var panel = all[id] = new Panel(plugin, id);
            if (panel.Typing && !(plugin.Window.Input.Active && Convs.IsTell(id) && plugin.TellWindow))
                panel.Input.Give(panel.Input.Target.Prefix, plugin.Window.Input.Take(panel.Input.Target));
        }

        var parts = c.Docks.Where(d => d?.Root is not null).ToDictionary(d => d, d => d.Root.Leaves().Count());
        Docks.Sync(c.Docks, c.Popouts);
        foreach (var d in c.Docks)
            if (parts.TryGetValue(d, out var had) && d.Root.Leaves().Count() < had)
                Shrink(d);
        Windows();
        plugin.KeepTellsApart();
    }

    public SavedLayout Layout(string name)
    {
        var l = SavedLayout.Of(name, plugin.Config.Popouts, plugin.Config.Docks);
        foreach (var d in l.Docks)
            if (windows.TryGetValue(d.Id, out var w) && !w.Fixed && w.DrawnSize.X >= 1)
                l.Spots.Add(
                    new SavedLayout.Spot
                    {
                        Id = d.Id,
                        At = w.At,
                        Size = w.DrawnSize,
                    }
                );
        return l;
    }

    public void Use(SavedLayout layout)
    {
        var c = plugin.Config;
        layout.Use(c.Popouts, c.Docks, id => !Convs.IsTab(id) || Names.Tab(id) is not null);
        if (c.Popouts.Contains(plugin.Window.View))
            plugin.Window.Open(Convs.Home);
        Sync();
        foreach (var s in layout.Spots)
            if (windows.TryGetValue(s.Id, out var w) && !w.Glued)
                w.Place(s.At, s.Size);
        plugin.Save();
    }

    private void Windows()
    {
        // Also the ones whose dock was replaced, as when another character logs in.
        foreach (var id in windows.Where(w => !plugin.Config.Docks.Contains(w.Value.Dock)).Select(w => w.Key).ToList())
        {
            system.RemoveWindow(windows[id]);
            system.RemoveWindow(speech[id]);
            windows.Remove(id);
            speech.Remove(id);
            plugin.Previews.Silent(id);
        }

        foreach (var d in plugin.Config.Docks)
            if (!windows.ContainsKey(d.Id))
            {
                system.AddWindow(windows[d.Id] = new PanelWindow(plugin, this, d));
                system.AddWindow(speech[d.Id] = new SpeechWindow(plugin, windows[d.Id]));
            }
    }

    private void Shrink(Dock d)
    {
        if (!windows.TryGetValue(d.Id, out var w) || w.Joined)
            return;
        var size = Docks.Measure(d.Root, Gap);
        if (size.X < 1 || size.Y < 1)
            return;
        if (w.Glued)
        {
            Thicken(d, size);
            return;
        }

        if (d.Small)
        {
            (d.Wide, d.Tall) = (size.X, size.Y);
            return;
        }

        if (d.Folded)
            size.Y = Head;
        var leaves = d.Root.Leaves().ToList();
        w.Place(new Vector2(leaves.Min(l => l.At.X), leaves.Min(l => l.At.Y)), size);
    }

    // How much is docked to that side of the main window. Without what has faded out, unless steady.
    public float Beside(DockSide side, bool steady = false)
    {
        foreach (var d in plugin.Config.Docks)
            if (d.Beside == side && windows.TryGetValue(d.Id, out var w) && w.Up)
                return steady ? w.Thick : MathF.Round(w.Thick * w.Shown);
        return 0;
    }

    // Whether what is docked to that side comes as far as its start or end.
    public bool Reaches(DockSide side, bool end, bool beyond = false) =>
        Beside(side) > 0
        && plugin.Config.Docks.Find(d => d.Beside == side && windows.TryGetValue(d.Id, out var w) && w.Up) is { } dock
        && (
            beyond ? (end ? dock.End > 1 : dock.Start < 0)
            : end ? dock.End >= 1
            : dock.Start <= 0
        );

    private static void Thicken(Dock d, Vector2 size) => d.Thick = Gap + (d.Beside is DockSide.Left or DockSide.Right ? size.X : size.Y);

    public List<(Vector2 At, Vector2 Size)> Taken() =>
        windows.Values.Where(w => w.DrawConditions()).Select(w => (w.At, w.DrawnSize)).ToList();

    // All next to the chat again, in rows that start a little higher each time.
    public void PutBack()
    {
        var (chat, view) = (plugin.Window, ImGui.GetMainViewport());
        var beside = UI.Draw.Px(35 + (plugin.Side.Tab.Length > 0 ? plugin.Side.Wide : 0));
        var whole = chat.Whole;
        var from = Math.Min(whole.At.X + whole.Size.X + beside, view.Pos.X + (view.Size.X / 2));
        var at = new Vector2(from, chat.At.Y);
        foreach (var w in windows.Values)
        {
            if (at.X > from && at.X + w.DrawnSize.X > view.Pos.X + view.Size.X)
                at = new Vector2(from, at.Y - UI.Draw.Px(28));
            at.X += w.PutBack(at).X + UI.Draw.Px(8);
        }
    }

    // The closed folder a tab goes into if it is let go now.
    public TabFolder? Into { get; set; }

    public void Down(Dock dock, string conv)
    {
        if (!plugin.Config.IsLocked(dock))
            press = new Press(dock.Id, conv, ImGui.GetMousePos(), null, InFolders());
    }

    private Dictionary<string, List<string>> InFolders() =>
        plugin.Config.Folders.DistinctBy(f => f.Id).ToDictionary(f => f.Id, f => f.Tabs.ToList());

    // It may have passed through some on its way out.
    private void PutBackInFolders(Press p)
    {
        foreach (var f in plugin.Config.Folders)
            if (p.Folders!.TryGetValue(f.Id, out var tabs))
                f.Tabs = tabs;
        Into = null;
    }

    // On a tab of the main window.
    public void Down(string conv) =>
        (press, Sliding) = (
            new Press(null, conv, ImGui.GetMousePos(), Convs.IsSide(conv) ? plugin.Config.SideOrder : plugin.Config.TabOrder, InFolders()),
            false
        );

    // A tab of the main window was put somewhere else. Stays on while letting go, so that doesn't open it.
    public bool Sliding { get; private set; }

    public unsafe void Update()
    {
        foreach (var w in windows.Values)
            w.Tick();
        layers.Update(windows.Values);
        var c = plugin.Config;
        var g = ImGui.GetCurrentContext();
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (Moving.Length > 0 && c.Docks.Find(d => d.Id == Moving) is { } done)
                Finish(done);
            if (press is not null)
            {
                if (Into is { } folder)
                    TabFolders.Put(c.Folders, folder, press.Conv);
                if (Into is not null || c.Folders.Exists(f => f.Tabs.Count == 0))
                {
                    TabFolders.Tidy(c.Folders);
                    plugin.Save();
                }
            }

            (press, Pick, Moving, Over, OverMain, Into, Barred) = (null, null, "", null, null, null, "");
            Unpush();
            return;
        }

        if (press is { Dock: null } tab && ImGui.IsMousePosValid())
        {
            var at = ImGui.GetMousePos();
            if (Convs.IsSide(tab.Conv))
            {
                if (plugin.Side.OnTabs(at, UI.Draw.Px(12)))
                    Sliding |=
                        (Sliding || Math.Abs(at.Y - tab.At.Y) >= UI.Draw.Px(5)) && plugin.Side.Slide(tab.Conv[Convs.Side.Length..], at.Y);
                else
                {
                    Sliding = true;
                    plugin.Config.SideOrder = tab.Order!;
                    press = null;
                    PullOut(tab.Conv);
                }
            }
            else if (plugin.Window.OnTabs(at, UI.Draw.Px(12)))
                Sliding |= (Sliding || Math.Abs(at.Y - tab.At.Y) >= UI.Draw.Px(5)) && plugin.Window.Slide(tab.Conv, at.Y);
            else if (ChatWindow.CanPop(tab.Conv))
            {
                // It may have passed others on its way out.
                plugin.Config.TabOrder = tab.Order!;
                PutBackInFolders(tab);
                press = null;
                PullOut(tab.Conv);
            }
        }

        if (press is { Dock: not null } p && ImGui.IsMousePosValid() && Vector2.Distance(ImGui.GetMousePos(), p.At) >= UI.Draw.Px(5))
        {
            if (c.Docks.Find(d => d.Id == p.Dock) is not { } dock || dock.Find(p.Conv) is not { } leaf)
                press = null;
            else if (dock.Alone() && dock.Beside == DockSide.Middle)
                (Pick, press) = ((dock.Id, null), null);
            else if (!Reorder(leaf, p.Conv, ImGui.GetMousePos()))
            {
                PutBackInFolders(p);
                var hold = new Vector2(Math.Min(UI.Draw.Px(40), leaf.Size.X / 2), Head / 2);
                var own = dock.Alone() ? Loose(dock) : TakeOut(dock, p.Conv);
                if (windows.TryGetValue(own.Id, out var w))
                    w.Place(ImGui.GetMousePos() - hold, own.Root.Size, false);
                (Pick, press) = ((own.Id, hold), null);
            }
        }

        var moving = g.MovingWindow.IsNull
            ? null
            : windows.Values.FirstOrDefault(w => !w.Fixed && !w.Dock.Small && w.Key == g.MovingWindow.RootWindow.ID);
        Moving = moving?.Dock.Id ?? "";
        (Over, OverMain, Barred) = (null, null, "");
        if (moving is not null)
            plugin.Window.Wake();
        if (moving is null || ImGui.GetIO().KeyShift)
            return;
        var under = g.HoveredWindowUnderMovingWindow.IsNull ? 0 : g.HoveredWindowUnderMovingWindow.RootWindow.ID;
        var mouse = ImGui.GetMousePos();
        if (plugin.Window.CanFocus && (under == 0 || under == plugin.Window.Key || under == plugin.Side.Key))
            OverMain =
                under != 0 && under == plugin.Side.Key && moving.Dock.Tabs().All(Convs.IsSide)
                    ? DockSide.Middle
                    : plugin.Window.SideAt(mouse);
        if (windows.Values.FirstOrDefault(w => w.Key == under && w != moving && w.Dock is { Small: false }) is not { } onto)
            return;
        if (c.IsLocked(onto.Dock))
        {
            Barred = onto.Dock.Id;
            return;
        }

        foreach (var l in onto.Dock.Root.Leaves().Where(l => l.Tabs.Exists(Visible)))
            if (mouse.X >= l.At.X && mouse.Y >= l.At.Y && mouse.X < l.At.X + l.Size.X && mouse.Y < l.At.Y + l.Size.Y)
                Over = (
                    onto.Dock.Id,
                    l,
                    onto is { Glued: true, Dock.Folded: true } ? DockSide.Middle
                    : mouse.X < l.At.X + l.List ? DockSide.Middle
                    : Docks.SideAt(l.At, l.Size, Math.Max(Head, l.Head), mouse, (moving.At, moving.DrawnSize))
                );
    }

    public void Join(string conv)
    {
        var c = plugin.Config;
        if (!plugin.TellWindow || !Convs.IsTell(conv) || c.Popouts.Contains(conv))
            return;
        plugin.Store.ShowTell(conv);
        c.Popouts.Add(conv);
        if (c.TellsEach)
        {
            TooMany(conv);
            Later();
            return;
        }

        Docks.Join(c.Docks, conv);
        if (c.MostTells > 0 && c.Docks.Find(d => d.Tells) is { } shared)
            foreach (
                var old in shared
                    .Tabs()
                    .Where(t =>
                        Convs.IsTell(t)
                        && t != conv
                        && plugin.Unseen(t) == 0
                        && shared.Find(t)!.Open != t
                        && !(all.GetValueOrDefault(t)?.Input.HasText ?? false)
                    )
                    .OrderByDescending(t => plugin.Store.Tells.ToList().IndexOf(t) is var i and >= 0 ? i : 999)
                    .Take(Math.Max(0, shared.Tabs().Count(Convs.IsTell) - c.MostTells))
                    .ToList()
            )
                c.Popouts.Remove(old);
        Later();
    }

    // With a window each it gets crowded sooner. The one nobody wrote in for the longest goes back.
    private void TooMany(string besides)
    {
        var c = plugin.Config;
        // One that came just now has no window yet.
        bool Alone(string t) =>
            c.Docks.Find(d => d.Find(t) is not null) is not { } d
            || (d is { Tells: false, Beside: DockSide.Middle } && d.Tabs().Count() == 1);
        var each = c.Popouts.Where(t => Convs.IsTell(t) && t != besides && Alone(t)).ToList();
        foreach (
            var old in each.Where(t => !(all.GetValueOrDefault(t)?.Input.HasText ?? false) && t != TypedIn)
                .OrderBy(t => plugin.Store.Get(t).LastOrDefault()?.Time ?? DateTime.MaxValue)
                .Take(Math.Max(0, each.Count + 1 - MostWindows))
                .ToList()
        )
            c.Popouts.Remove(old);
    }

    public void Gather()
    {
        var c = plugin.Config;
        // A window for each only opens once something is said, or all of them would at once.
        if (c.TellsEach)
        {
            Scatter();
            return;
        }

        foreach (var t in plugin.ShownTells().Reverse())
            if (!c.Popouts.Contains(t))
                c.Popouts.Add(t);
        foreach (var t in c.Popouts.Where(Convs.IsTell).ToList())
            Docks.Join(c.Docks, t);
        plugin.Previews.DropTells();
        if (Convs.IsTell(plugin.Window.View) && c.Popouts.Contains(plugin.Window.View))
            plugin.Window.Open(Convs.Home);
        Later();
    }

    // Back to the main window, except those popped out one by one.
    public void Scatter(bool each = false)
    {
        var c = plugin.Config;
        if (each)
            c.Popouts.RemoveAll(Convs.IsTell);
        foreach (var d in c.Docks.Where(d => d.Tells))
            c.Popouts.RemoveAll(t => Convs.IsTell(t) && d.Find(t) is not null);
        Later();
    }

    public void Forget()
    {
        var c = plugin.Config;
        if (!plugin.TellWindow)
            return;
        var known = plugin.Store.Tells.ToHashSet();
        if (c.Popouts.RemoveAll(t => Convs.IsTell(t) && !known.Contains(t)) > 0)
            Later();
    }

    private void Later()
    {
        if (later)
            return;
        later = true;
        Svc.Framework.RunOnTick(() =>
        {
            later = false;
            Sync();
            plugin.SavePlaces();
        });
    }

    public bool Show(string conv, bool type)
    {
        if (!plugin.TellWindow || !Convs.IsTell(conv) || plugin.HidesTells || !Ready || all.ContainsKey(conv))
            return false;
        Join(conv);
        Svc.Framework.RunOnTick(() =>
        {
            if (Raise(conv) && type && all[conv].Typing)
                all[conv].Input.Focus();
        });
        return true;
    }

    // As another tab next to one that is there already.
    public void Add(Dock dock, string beside, string conv)
    {
        var c = plugin.Config;
        if (!c.Docks.Contains(dock) || dock.Find(beside) is not { } leaf)
            return;
        if (!c.Popouts.Contains(conv))
        {
            plugin.Window.MoveOut(conv);
            leaf.Tabs.Add(conv);
        }

        Sync();
        Raise(conv);
        plugin.SavePlaces();
    }

    // How often it still has to be drawn before it is known whether everything fits.
    public int Fitting { get; set; }

    // Whether its window is a new one.
    public bool ShowPins()
    {
        var c = plugin.Config;
        var made = !c.Popouts.Contains(Convs.Pinned);
        if (made)
        {
            plugin.Window.MoveOut(Convs.Pinned);
            Sync();
            if (c.Docks.Find(d => d.Find(Convs.Pinned) is not null) is { } dock)
                dock.ClickThrough = true;
            plugin.SavePlaces();
        }

        Raise(Convs.Pinned);
        Fitting = 3;
        return made;
    }

    private bool Reorder(DockPart leaf, string conv, Vector2 mouse)
    {
        var slack = UI.Draw.Px(12);
        if (
            leaf.Tabs.Count < 2
            || mouse.Y < leaf.At.Y - slack
            || mouse.Y > leaf.At.Y + (leaf.List > 0 ? leaf.Size.Y : Math.Max(Head, leaf.Head)) + slack
            || mouse.X < leaf.At.X - slack
            || mouse.X > leaf.At.X + (leaf.List > 0 ? leaf.List : leaf.Size.X) + slack
        )
            return false;
        if (leaf.IsBeside() && plugin.Config.Folders is { Count: > 0 } folders)
            return Refile(leaf, folders, conv, mouse.Y);
        var y = Math.Clamp(mouse.Y, leaf.At.Y + UI.Draw.Px(4), leaf.At.Y + Math.Max(Head, leaf.Head) - UI.Draw.Px(4));
        bool Before((Vector2 From, Vector2 To) spot) =>
            leaf.Style switch
            {
                TabStyle.Side or TabStyle.Icons => (spot.From.Y + spot.To.Y) / 2 < mouse.Y,
                TabStyle.Stacked => spot.To.Y <= y || (spot.From.Y <= y && (spot.From.X + spot.To.X) / 2 < mouse.X),
                _ => (spot.From.X + spot.To.X) / 2 < mouse.X,
            };
        var to = leaf.Tabs.Count(c => c != conv && spots.TryGetValue(c, out var spot) && Before(spot));
        if (leaf.Tabs.IndexOf(conv) == to)
            return true;
        leaf.Tabs.Remove(conv);
        leaf.Tabs.Insert(Math.Min(to, leaf.Tabs.Count), conv);
        plugin.SavePlaces();
        return true;
    }

    // In a list with folders, into and out of them as well.
    private bool Refile(DockPart leaf, List<TabFolder> folders, string conv, float y)
    {
        var rows = TabFolders.Rows(leaf.Tabs.Where(Visible), folders);
        float Middle(TabFolders.Row r) =>
            spots.TryGetValue(r.IsHead ? r.Folder!.Key() : r.Conv, out var s) ? (s.From.Y + s.To.Y) / 2 : float.MaxValue;
        var spot = TabFolders.Where(rows, Middle, UI.Draw.Px(leaf.Style == TabStyle.Icons ? 15 : 12), conv, y);
        Into = spot.Closed ? spot.Folder : null;
        if (spot.Closed)
            return true;
        if (spot.Folder is { } folder)
        {
            var inside = rows.Where(r => r.Folder == folder && !r.IsHead).Select(r => r.Conv).ToList();
            if (inside.IndexOf(conv) == spot.At)
                return true;
            var others = inside.Where(c => c != conv).ToList();
            TabFolders.Put(folders, folder, conv, others, spot.At);
            // The folder stays where it is, also when this was the first of its tabs in here.
            if (others.Count > 0)
            {
                leaf.Tabs.Remove(conv);
                leaf.Tabs.Insert(leaf.Tabs.FindIndex(others.Contains) + 1, conv);
            }
        }
        else
        {
            TabFolders.Put(folders, null, conv);
            var next = TabFolders.Move(leaf.Tabs, folders, conv, spot.At);
            if (next.SequenceEqual(leaf.Tabs))
                return true;
            leaf.Tabs = next;
        }

        plugin.Save();
        return true;
    }

    private void PullOut(string conv)
    {
        var c = plugin.Config;
        if (!c.Popouts.Contains(conv))
        {
            plugin.Window.MoveOut(conv);
            Sync();
            plugin.SavePlaces();
        }

        if (c.Docks.Find(d => d.Find(conv) is not null) is not { } dock || c.IsLocked(dock))
            return;
        if (!dock.Alone())
            dock = TakeOut(dock, conv);
        else if (dock.Beside != DockSide.Middle)
            Loose(dock);
        if (!windows.TryGetValue(dock.Id, out var w))
            return;
        w.Restore();
        var hold = new Vector2(UI.Draw.Px(40), Head / 2);
        w.Carry(ImGui.GetMousePos() - hold);
        Pick = (dock.Id, hold);
    }

    // Once nothing is docked to it any more, the chat goes back to where it was before it had to make room.
    private void Unpush()
    {
        var c = plugin.Config;
        if (
            c.PushedFrom is not { } from
            || c.PushedTo is not { } to
            || c.Docks.Exists(d => d.Beside != DockSide.Middle)
            || !plugin.Window.CanFocus
        )
            return;
        (c.PushedFrom, c.PushedTo) = (null, null);
        if (Vector2.Distance(plugin.Window.At, to) < 2)
            plugin.Window.Shift(from - to);
        plugin.SavePlaces();
    }

    private void Return(Dock dock)
    {
        var c = plugin.Config;
        var front = dock.Root.Leaves().First().Open;
        var tabs = dock.Tabs().ToList();
        c.Popouts.RemoveAll(tabs.Contains);
        Sync();
        // With all tells in one popout, opening one would send it straight back there.
        if (Convs.IsSide(front))
            plugin.Side.Show(front[Convs.Side.Length..]);
        else if (!(plugin.TellWindow && Convs.IsTell(front)))
            plugin.Window.Open(front);
        plugin.SavePlaces();
    }

    private Dock Loose(Dock dock)
    {
        var size = Docks.Measure(dock.Root, Gap);
        (dock.Beside, dock.Folded, dock.Start, dock.End) = (DockSide.Middle, false, 0, 1);
        if (windows.TryGetValue(dock.Id, out var w))
            w.Place(w.At + new Vector2(UI.Draw.Px(24)), size);
        return dock;
    }

    private void Glue(Dock dock, DockSide side)
    {
        var chat = plugin.Window;
        var size = windows[dock.Id].DrawnSize;
        if (dock.Folded)
            size.Y = dock.Tall;
        Docks.Glue(plugin.Config.Docks, dock, side, side is DockSide.Left or DockSide.Right ? size.X : size.Y, Gap);
        Windows();
        var c = plugin.Config;
        var (whole, was) = (chat.Room, chat.At);
        chat.Shift(Screens.Keep(whole.At, whole.Size) - whole.At);
        if (chat.At != was)
            (c.PushedFrom, c.PushedTo) = (c.PushedTo is { } to && Vector2.Distance(to, was) < 2 ? c.PushedFrom : was, chat.At);
        plugin.SavePlaces();
    }

    public void Lies(string conv, Vector2 at, Vector2 size) => spots[conv] = (at, at + size);

    private Dock TakeOut(Dock dock, string conv)
    {
        var parts = dock.Root.Leaves().Count();
        var own = Docks.Take(plugin.Config.Docks, dock, conv);
        if (dock.Root.Leaves().Count() < parts)
            Shrink(dock);
        Windows();
        if (windows.TryGetValue(own.Id, out var w))
            w.Place(own.Root.At + new Vector2(UI.Draw.Px(24)), own.Root.Size);
        return own;
    }

    public void Separate(string conv)
    {
        if (plugin.Config.Docks.Find(d => d.Find(conv) is not null) is not { } dock)
            return;
        if (dock.Alone() && dock.Beside == DockSide.Middle)
            return;
        Raise((dock.Alone() ? Loose(dock) : TakeOut(dock, conv)).Tabs().First());
        plugin.SavePlaces();
    }

    private void Finish(Dock moved)
    {
        if (OverMain is { } side)
        {
            if (side == DockSide.Middle)
                Return(moved);
            else
                Glue(moved, side);
            return;
        }

        if (Over is not { } o || plugin.Config.Docks.Find(d => d.Id == o.Dock) is not { } onto || !windows.TryGetValue(onto.Id, out var w))
            return;
        // Next to the chat its length is given, so the two share the place of the one. The other way it gets thicker.
        var flat = onto.Beside is DockSide.Above or DockSide.Below;
        var thicker = w.Glued && o.Side != DockSide.Middle && flat == (o.Side is DockSide.Above or DockSide.Below);
        if (thicker && windows.TryGetValue(moved.Id, out var from))
            Docks.Layout(
                moved.Root,
                o.Leaf.At,
                flat ? from.DrawnSize with { X = o.Leaf.Size.X } : from.DrawnSize with { Y = o.Leaf.Size.Y },
                Gap,
                Visible
            );
        Docks.Drop(plugin.Config.Docks, moved, o.Leaf, o.Side);
        if (thicker)
            Thicken(onto, Docks.Measure(onto.Root, Gap));
        else if (o.Side != DockSide.Middle && !w.Joined && !w.Glued)
        {
            w.Fold(false);
            var size = Docks.Measure(onto.Root, Gap);
            var more = size - w.DrawnSize;
            w.Place(w.At - new Vector2(o.Side == DockSide.Left ? more.X : 0, o.Side == DockSide.Above ? more.Y : 0), size);
        }

        Windows();
        w.BringToFront();
        plugin.SavePlaces();
    }

    private sealed record Press(
        string? Dock,
        string Conv,
        Vector2 At,
        List<string>? Order = null,
        Dictionary<string, List<string>>? Folders = null
    );
}
