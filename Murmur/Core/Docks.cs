using System.Numerics;

namespace Murmur.Core;

public enum TabStyle
{
    Row,
    Stacked,
    Side,
    Icons,
}

public enum DockSide
{
    Middle,
    Left,
    Right,
    Above,
    Below,
}

public static class Docks
{
    public static void Sync(List<Dock> docks, IReadOnlyCollection<string> panels)
    {
        var seen = new HashSet<string>();
        docks.RemoveAll(d => d?.Root is null);
        foreach (var d in docks)
        foreach (var l in d.Root.Leaves())
            l.Tabs.RemoveAll(c => !panels.Contains(c) || !seen.Add(c));
        docks.RemoveAll(d => !Tidy(d));
        foreach (var c in panels)
            if (seen.Add(c))
                docks.Add(Alone(docks, c));
    }

    public static void Join(List<Dock> docks, string conv)
    {
        if (docks.Exists(d => d.Tells && d.Find(conv) is not null))
            return;
        foreach (var d in docks)
            if (d.Find(conv) is { } was)
                was.Tabs.Remove(conv);
        docks.RemoveAll(d => !Tidy(d));
        if (docks.Find(d => d.Tells) is not { } shared)
        {
            shared = Alone(docks, conv, "tells");
            shared.Tells = true;
            docks.Add(shared);
            return;
        }

        (shared.Root.Leaves().FirstOrDefault(l => l.Tabs.Exists(Convs.IsTell)) ?? shared.Root.Leaves().First()).Tabs.Add(conv);
    }

    private static Dock Alone(List<Dock> docks, string conv, string? name = null)
    {
        var id = name ??= conv;
        for (var n = 2; docks.Exists(d => d.Id == id); n++)
            id = $"{name}~{n}";
        return new Dock
        {
            Id = id,
            Root = new DockPart { Tabs = [conv], Open = conv },
        };
    }

    private static bool Tidy(Dock d)
    {
        if (Tidy(d.Root) is not { } root)
            return false;
        d.Root = root;
        return true;
    }

    private static DockPart? Tidy(DockPart p)
    {
        if (p.IsSplit())
        {
            (p.A, p.B) = (Tidy(p.A!), Tidy(p.B!));
            return p.IsSplit() ? p : p.A ?? p.B;
        }

        if (p.Tabs.Count == 0)
            return null;
        if (!p.Tabs.Contains(p.Open))
            p.Open = p.Tabs[0];
        return p;
    }

    public static Dock Take(List<Dock> docks, Dock from, string conv)
    {
        var leaf = from.Find(conv)!;
        var at = leaf.Tabs.IndexOf(conv);
        leaf.Tabs.Remove(conv);
        if (leaf.Open == conv && leaf.Tabs.Count > 0)
            leaf.Open = leaf.Tabs[Math.Min(at, leaf.Tabs.Count - 1)];
        if (!Tidy(from))
            docks.Remove(from);
        var own = Alone(docks, conv);
        (own.Root.At, own.Root.Size) = (leaf.At, leaf.Size);
        docks.Add(own);
        return own;
    }

    public static void Drop(List<Dock> docks, Dock from, DockPart onto, DockSide side)
    {
        docks.Remove(from);
        if (from.Tells)
            foreach (var d in docks)
                if (d.Root.Leaves().Contains(onto))
                    d.Tells = true;
        if (side == DockSide.Middle)
        {
            var front = from.Root.Leaves().First().Open;
            onto.Tabs.AddRange(from.Tabs().ToList());
            onto.Open = front;
            return;
        }

        var old = new DockPart
        {
            Tabs = onto.Tabs,
            Open = onto.Open,
            At = onto.At,
            Size = onto.Size,
        };
        (onto.Tabs, onto.Open, onto.Down, onto.Share) = ([], "", side is DockSide.Above or DockSide.Below, 0.5f);
        (onto.A, onto.B) = side is DockSide.Left or DockSide.Above ? (from.Root, old) : (old, from.Root);
    }

    // The newest goes next to the chat.
    public static void Glue(List<Dock> docks, Dock moved, DockSide side, float thick, float gap)
    {
        (moved.Folded, moved.Small) = (false, false);
        if (docks.Find(d => d != moved && d.Beside == side) is not { } there)
        {
            (moved.Beside, moved.Thick) = (side, thick);
            return;
        }

        docks.Remove(moved);
        there.Folded = false;
        there.Tells |= moved.Tells;
        var first = side is DockSide.Right or DockSide.Below;
        var share = thick / Math.Max(1, thick + there.Thick);
        there.Root = new DockPart
        {
            A = first ? moved.Root : there.Root,
            B = first ? there.Root : moved.Root,
            Down = side is DockSide.Above or DockSide.Below,
            Share = first ? share : 1 - share,
        };
        there.Thick += thick + gap;
    }

    // From where to where along a side of the main window. Before and after is what sticks out around the corners.
    public static (float From, float To) Along(Dock d, float full, float least, float before, float after)
    {
        var from = d.Start < 0 ? -before : d.Start * full;
        var to = d.End > 1 ? full + after : d.End * full;
        least = Math.Min(least, full);
        if (to - from >= least)
            return (MathF.Round(from), MathF.Round(to));
        from = Math.Clamp(from, 0, full - least);
        return (MathF.Round(from), MathF.Round(from + least));
    }

    // An end of it is pulled to there. It stays at the corners of the main window for a bit.
    public static void Pull(Dock d, bool end, float to, float full, float least, float before, float after, float near)
    {
        var at = end ? to : full - to;
        var beyond = end ? after : before;
        var room = end ? full - Math.Max(0, d.Start * full) : Math.Min(1, d.End) * full;
        at = Math.Max(at, full - room + Math.Min(least, full));
        var part =
            at > full + (beyond / 2) && beyond > 0 ? 2
            : at > full - near ? 1
            : at / full;
        if (end)
            d.End = part;
        else
            d.Start = 1 - part;
    }

    public static Vector2 Measure(DockPart p, float gap)
    {
        if (!p.IsSplit())
            return p.Size;
        var (a, b) = (Measure(p.A!, gap), Measure(p.B!, gap));
        var (first, both) = p.Down ? (a.Y, a.Y + b.Y) : (a.X, a.X + b.X);
        if (both > 0)
            p.Share = first / both;
        return p.Down ? new Vector2(Math.Max(a.X, b.X), both + gap) : new Vector2(both + gap, Math.Max(a.Y, b.Y));
    }

    public static bool Layout(DockPart p, Vector2 at, Vector2 size, float gap, Func<string, bool> shows)
    {
        if (!p.IsSplit())
        {
            if (!p.Tabs.Exists(c => shows(c)))
                return false;
            (p.At, p.Size) = (at, size);
            return true;
        }

        var (a, b) = (Shows(p.A!, shows), Shows(p.B!, shows));
        if (!a || !b)
            return (a && Layout(p.A!, at, size, gap, shows)) || (b && Layout(p.B!, at, size, gap, shows));
        (p.At, p.Size) = (at, size);
        var room = Math.Max(2, (p.Down ? size.Y : size.X) - gap);
        var first = MathF.Round(room * Math.Clamp(p.Share, 0.05f, 0.95f));
        if (p.Down)
        {
            Layout(p.A!, at, size with { Y = first }, gap, shows);
            Layout(p.B!, at + new Vector2(0, first + gap), size with { Y = room - first }, gap, shows);
        }
        else
        {
            Layout(p.A!, at, size with { X = first }, gap, shows);
            Layout(p.B!, at + new Vector2(first + gap, 0), size with { X = room - first }, gap, shows);
        }

        return true;
    }

    public static bool Shows(DockPart p, Func<string, bool> shows) => p.Leaves().Any(l => l.Tabs.Exists(c => shows(c)));

    public static Vector2 Least(DockPart p, Vector2 one, float gap)
    {
        if (!p.IsSplit())
            return one;
        var (a, b) = (Least(p.A!, one, gap), Least(p.B!, one, gap));
        return p.Down ? new Vector2(Math.Max(a.X, b.X), a.Y + b.Y + gap) : new Vector2(a.X + b.X + gap, Math.Max(a.Y, b.Y));
    }

    // On the names it becomes a tab. Below them, a wide one is mostly for left and right, and a tall one for above and below.
    public static DockSide SideAt(Vector2 at, Vector2 size, float head, Vector2 mouse, (Vector2 At, Vector2 Size)? moved = null)
    {
        if (mouse.Y - at.Y < head)
            return DockSide.Middle;
        var body = Vector2.Max(size - new Vector2(0, head), Vector2.One);
        Vector2 In(Vector2 spot) => (spot - at - new Vector2(0, head)) / body;
        var r = In(mouse);
        var (x, y) = (Math.Min(r.X, 1 - r.X), Math.Min(r.Y, 1 - r.Y));
        var (across, down) = (r.X < 0.5f ? DockSide.Left : DockSide.Right, r.Y < 0.5f ? DockSide.Above : DockSide.Below);
        var (wide, tall) = (size.X >= size.Y * 1.5f, size.Y >= size.X * 1.5f);
        if (!wide && !tall)
            return x > 0.28f && y > 0.28f ? DockSide.Middle
                : x < y ? across
                : down;

        var (along, over) = wide ? (x, y) : (y, x);
        if (over < 0.12f)
            return wide ? down : across;
        if (along < 0.38f)
            return wide ? across : down;
        // It is held by its name, so most of a smaller one can be over a half the mouse isn't in.
        if (moved is { } m && (wide ? m.Size.X < size.X * 0.75f : m.Size.Y < size.Y * 0.75f))
        {
            var mid = In(m.At + (m.Size / 2));
            var part = wide ? mid.X : mid.Y;
            if (part is < 0.35f or > 0.65f)
                return wide ? (part < 0.5f ? DockSide.Left : DockSide.Right)
                    : part < 0.5f ? DockSide.Above
                    : DockSide.Below;
        }

        return over > 0.28f ? DockSide.Middle
            : wide ? down
            : across;
    }
}
