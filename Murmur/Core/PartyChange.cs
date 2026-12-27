namespace Murmur.Core;

public sealed class PartyChange
{
    private List<Member>? known,
        seen;

    public void Clear() => known = seen = null;

    public List<Line> Look(IReadOnlyList<Member>? now)
    {
        if (now is null)
        {
            seen = null;
            return [];
        }
        var last = seen;
        seen = [.. now];
        if (known is null)
        {
            known = seen;
            return [];
        }
        // The list comes in piece by piece when you join, so wait until it is the same twice in a row.
        if (last is null || !Same(last, seen))
            return [];
        var joined = seen.Where(m => !known.Exists(k => Is(k, m))).ToList();
        var left = known.Where(k => !seen.Exists(m => Is(k, m))).ToList();
        var alone = known.Count == 0;
        known = seen;
        var lines = new List<Line>();
        if (left.Count > 0)
            lines.Add(seen.Count == 0 && left.Count > 1 ? new("You're no longer in a party", [], "") : new("", left, " left the party"));
        if (joined.Count > 0)
            lines.Add(alone && joined.Count > 1 ? new("You're in a party with ", joined, "") : new("", joined, " joined the party"));
        return lines;
    }

    private static bool Is(Member a, Member b) => a.Name == b.Name && a.World == b.World;

    private static bool Same(List<Member> a, List<Member> b) => a.Count == b.Count && a.TrueForAll(m => b.Exists(o => Is(m, o)));

    public sealed record Member(string Name, string World, byte Job);

    public sealed record Line(string Before, IReadOnlyList<Member> Who, string After);
}
