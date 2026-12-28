using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

public sealed class Panels(Plugin plugin, WindowSystem system)
{
    private const int MostTells = 12;

    private readonly Dictionary<string, Panel> all = [];
    private readonly Dictionary<string, PanelWindow> windows = [];
    private Press? press;
    private bool later;
    private readonly Dictionary<string, float> middles = [];

    public string Moving { get; private set; } = "";

    public (string Dock, DockPart Leaf, DockSide Side)? Over { get; private set; }

    public IReadOnlyDictionary<string, Panel> All => all;

    public static float Gap => UI.Draw.Px(5);

    public static float Head => UI.Draw.Px(26);

    private bool Ready => plugin.Config.Shown && ChatWindow.GameReady;

    public (string Dock, Vector2? At)? Pick { get; set; }

    public bool Visible(string conv) => all.ContainsKey(conv) && !(plugin.HidesTells && Convs.IsTell(conv));

    public Panel? For(string conv) => Ready && Visible(conv) ? all[conv] : null;

    public void OnReceived(ChatMessage m)
    {
        foreach (var p in all.Values)
            p.OnReceived(m);
    }

    public bool Minimised(string conv) => plugin.Config.Docks.Exists(d => d.Small && d.Find(conv) is not null);

    public bool Raise(string conv)
    {
        if (For(conv) is null || plugin.Config.Docks.Find(d => d.Find(conv) is not null) is not { } dock)
            return false;
        dock.Find(conv)!.Open = conv;
        if (windows.TryGetValue(dock.Id, out var w))
        {
            w.Restore();
            w.Fold(false);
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
            if (panel.Typing && !(plugin.Window.Input.Active && Convs.IsTell(id) && c.TellWindow))
                panel.Input.Give(panel.Input.Target.Prefix, plugin.Window.Input.Take(panel.Input.Target));
        }

        var parts = c.Docks.Where(d => d?.Root is not null).ToDictionary(d => d, d => d.Root.Leaves().Count());
        Docks.Sync(c.Docks, c.Popouts);
        foreach (var d in c.Docks)
            if (parts.TryGetValue(d, out var had) && d.Root.Leaves().Count() < had)
                Shrink(d);
        Windows();
    }

    private void Windows()
    {
        foreach (var id in windows.Keys.Except(plugin.Config.Docks.Select(d => d.Id)).ToList())
        {
            system.RemoveWindow(windows[id]);
            windows.Remove(id);
        }

        foreach (var d in plugin.Config.Docks)
            if (!windows.ContainsKey(d.Id))
                system.AddWindow(windows[d.Id] = new PanelWindow(plugin, this, d, windows.Count));
    }

    private void Shrink(Dock d)
    {
        if (!windows.TryGetValue(d.Id, out var w) || w.Joined)
            return;
        var size = Docks.Measure(d.Root, Gap);
        if (size.X < 1 || size.Y < 1)
            return;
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

    public List<(Vector2 At, Vector2 Size)> Taken() =>
        windows.Values.Where(w => w.DrawConditions()).Select(w => (w.At, w.DrawnSize)).ToList();

    // All next to the chat again, in rows that start a little higher each time.
    public void PutBack()
    {
        var (chat, view) = (plugin.Window, ImGui.GetMainViewport());
        var beside = UI.Draw.Px(35 + (plugin.Side.Tab.Length > 0 ? plugin.Config.SideWidth : 0));
        var from = Math.Min(chat.At.X + chat.Width + beside, view.Pos.X + (view.Size.X / 2));
        var at = new Vector2(from, chat.At.Y);
        foreach (var w in windows.Values)
        {
            if (at.X > from && at.X + w.DrawnSize.X > view.Pos.X + view.Size.X)
                at = new Vector2(from, at.Y - UI.Draw.Px(28));
            at.X += w.PutBack(at).X + UI.Draw.Px(8);
        }
    }

    public void Down(Dock dock, string conv)
    {
        if (!dock.Locked)
            press = new Press(dock.Id, conv, ImGui.GetMousePos());
    }

    public unsafe void Update()
    {
        var c = plugin.Config;
        var g = ImGui.GetCurrentContext();
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (Moving.Length > 0 && c.Docks.Find(d => d.Id == Moving) is { } done)
                Finish(done);
            (press, Pick, Moving, Over) = (null, null, "", null);
            return;
        }

        if (press is { } p && ImGui.IsMousePosValid() && Vector2.Distance(ImGui.GetMousePos(), p.At) >= UI.Draw.Px(5))
        {
            if (c.Docks.Find(d => d.Id == p.Dock) is not { } dock || dock.Find(p.Conv) is not { } leaf)
                press = null;
            else if (dock.Alone())
                (Pick, press) = ((dock.Id, null), null);
            else if (!Reorder(leaf, p.Conv, ImGui.GetMousePos()))
            {
                var hold = new Vector2(Math.Min(UI.Draw.Px(40), leaf.Size.X / 2), Head / 2);
                var own = TakeOut(dock, p.Conv);
                if (windows.TryGetValue(own.Id, out var w))
                    w.Place(ImGui.GetMousePos() - hold, own.Root.Size, false);
                (Pick, press) = ((own.Id, hold), null);
            }
        }

        var moving = g.MovingWindow.IsNull
            ? null
            : windows.Values.FirstOrDefault(w => !w.Joined && !w.Dock.Small && w.Key == g.MovingWindow.RootWindow.ID);
        Moving = moving?.Dock.Id ?? "";
        Over = null;
        if (moving is null || ImGui.GetIO().KeyShift || g.HoveredWindowUnderMovingWindow.IsNull)
            return;
        var under = g.HoveredWindowUnderMovingWindow.RootWindow.ID;
        var mouse = ImGui.GetMousePos();
        if (windows.Values.FirstOrDefault(w => w.Key == under && w != moving && w.Dock is { Small: false, Locked: false }) is not { } onto)
            return;
        foreach (var l in onto.Dock.Root.Leaves().Where(l => l.Tabs.Exists(Visible)))
            if (mouse.X >= l.At.X && mouse.Y >= l.At.Y && mouse.X < l.At.X + l.Size.X && mouse.Y < l.At.Y + l.Size.Y)
                Over = (onto.Dock.Id, l, Docks.SideAt(l.At, l.Size, Head, mouse));
    }

    public void Join(string conv)
    {
        var c = plugin.Config;
        if (!c.TellWindow || !Convs.IsTell(conv) || c.Popouts.Contains(conv))
            return;
        plugin.Store.ShowTell(conv);
        c.Popouts.Add(conv);
        Docks.Join(c.Docks, conv);
        if (c.Docks.Find(d => d.Tells) is { } shared)
            foreach (
                var old in shared
                    .Tabs()
                    .Where(t =>
                        Convs.IsTell(t) && t != conv && shared.Find(t)!.Open != t && !(all.GetValueOrDefault(t)?.Input.HasText ?? false)
                    )
                    .OrderByDescending(t => plugin.Store.Tells.ToList().IndexOf(t) is var i and >= 0 ? i : 999)
                    .Take(Math.Max(0, shared.Tabs().Count(Convs.IsTell) - MostTells))
                    .ToList()
            )
                c.Popouts.Remove(old);
        Later();
    }

    public void Gather()
    {
        var c = plugin.Config;
        foreach (var t in plugin.Store.Tells.Where(t => !plugin.IsMuted(t)).Take(8).Reverse())
            if (!c.Popouts.Contains(t))
                c.Popouts.Add(t);
        foreach (var t in c.Popouts.Where(Convs.IsTell).ToList())
            Docks.Join(c.Docks, t);
        plugin.Previews.DropTells();
        if (Convs.IsTell(plugin.Window.View) && c.Popouts.Contains(plugin.Window.View))
            plugin.Window.Open(Convs.Home);
        Later();
    }

    public void Forget()
    {
        var c = plugin.Config;
        if (!c.TellWindow)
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
            plugin.Save();
        });
    }

    public bool Show(string conv, bool type)
    {
        if (!plugin.Config.TellWindow || !Convs.IsTell(conv) || plugin.HidesTells || !Ready || all.ContainsKey(conv))
            return false;
        Join(conv);
        Svc.Framework.RunOnTick(() =>
        {
            if (Raise(conv) && type && all[conv].Typing)
                all[conv].Input.Focus();
        });
        return true;
    }

    private bool Reorder(DockPart leaf, string conv, Vector2 mouse)
    {
        var slack = UI.Draw.Px(12);
        if (
            leaf.Tabs.Count < 2
            || mouse.Y < leaf.At.Y - slack
            || mouse.Y > leaf.At.Y + Head + slack
            || mouse.X < leaf.At.X - slack
            || mouse.X > leaf.At.X + leaf.Size.X + slack
        )
            return false;
        var to = leaf.Tabs.Count(c => c != conv && middles.TryGetValue(c, out var x) && x < mouse.X);
        if (leaf.Tabs.IndexOf(conv) == to)
            return true;
        leaf.Tabs.Remove(conv);
        leaf.Tabs.Insert(Math.Min(to, leaf.Tabs.Count), conv);
        plugin.Save();
        return true;
    }

    public void Middle(string conv, float x) => middles[conv] = x;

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
        if (plugin.Config.Docks.Find(d => d.Find(conv) is not null) is not { } dock || dock.Alone())
            return;
        Raise(TakeOut(dock, conv).Tabs().First());
        plugin.Save();
    }

    private void Finish(Dock moved)
    {
        if (Over is not { } o || plugin.Config.Docks.Find(d => d.Id == o.Dock) is not { } onto || !windows.TryGetValue(onto.Id, out var w))
            return;
        Docks.Drop(plugin.Config.Docks, moved, o.Leaf, o.Side);
        if (o.Side != DockSide.Middle && !w.Joined)
        {
            w.Fold(false);
            var size = Docks.Measure(onto.Root, Gap);
            var more = size - w.DrawnSize;
            w.Place(w.At - new Vector2(o.Side == DockSide.Left ? more.X : 0, o.Side == DockSide.Above ? more.Y : 0), size);
        }

        Windows();
        w.BringToFront();
        plugin.Save();
    }

    private sealed record Press(string Dock, string Conv, Vector2 At);
}
