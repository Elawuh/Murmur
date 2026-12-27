using System.Globalization;

namespace Murmur.Core;

public sealed class Haul
{
    private int items;
    private long gil,
        exp;
    private readonly List<(string Name, long Count)> others = [];

    public void Add(Loot l)
    {
        items += l.Items;
        gil += l.Gil;
        exp += l.Exp;
        if (l.Other.Length == 0)
            return;
        var at = others.FindIndex(o => o.Name == l.Other);
        if (at < 0)
            others.Add((l.Other, l.Others));
        else
            others[at] = (l.Other, others[at].Count + l.Others);
    }

    public string Text()
    {
        static string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);
        var parts = new List<string>();
        if (items > 0)
            parts.Add(items == 1 ? "1 item" : N(items) + " items");
        if (gil > 0)
            parts.Add(N(gil) + " gil");
        parts.AddRange(others.Take(2).Select(o => $"{N(o.Count)} {o.Name}"));
        if (others.Count > 2)
            parts.Add($"{others.Count - 2} more kinds");
        var onlyExp = parts.Count == 0;
        if (exp > 0)
            parts.Add(N(exp) + " EXP");
        return (onlyExp ? "Gained " : "Obtained ") + string.Join(" · ", parts);
    }
}
