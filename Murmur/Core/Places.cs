using System.Text.RegularExpressions;

namespace Murmur.Core;

public static partial class Places
{
    private const string Gap = @"[\s,.\-–|/:;•·()\[\]]{0,5}";

    public static readonly string[] Districts = ["Mist", "Lavender Beds", "Goblet", "Shirogane", "Empyreum"];

    [GeneratedRegex(
        @"\bw(?:ard)?\.?\s{0,2}#?(?<w>[0-9]{1,2})(?!\d)"
            + Gap
            + @"(?:(?<s>sub(?:division)?)\b"
            + Gap
            + @")?(?:(?<p>p(?:lot)?)|a(?:pt|partment)?)\.?\s{0,2}#?(?<n>[0-9]{1,3})(?!\d)(?:\s?\(?(?<s2>sub(?:division)?)\b\)?)?",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex WardFirst();

    [GeneratedRegex(
        @"\b(?<p>p(?:lot)?)\.?\s{0,2}#?(?<n>[0-9]{1,2})(?!\d)" + Gap + @"w(?:ard)?\.?\s{0,2}#?(?<w>[0-9]{1,2})(?!\d)",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex PlotFirst();

    [GeneratedRegex(
        @"\b(?:the\s+)?(?:(?<Mist>mist)|(?<Lav>lav(?:ender)?\s?beds?|lavender|lb)|(?<Gob>goblet|gob)|(?<Shiro>shiro(?:gane)?)|(?<Emp>empy(?:reum)?))\b",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex District();

    [GeneratedRegex(
        @"\(?\bx\s?[:=]?\s?(?<x>[0-9]{1,2}(?:\.[0-9]{1,2})?)\s?[,;/|\s]\s?y\s?[:=]?\s?(?<y>[0-9]{1,2}(?:\.[0-9]{1,2})?)(?!\d|\.\d)(?:\s?\))?|\(\s?(?<x>[0-9]{1,2}\.[0-9])\s?,\s?(?<y>[0-9]{1,2}\.[0-9])\s?\)",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Spot();

    [GeneratedRegex(@"\b\p{Lu}\p{L}{3,}\b")]
    private static partial Regex Word();

    public static List<Found> Find(string text, string whole, Func<string, string?> world)
    {
        var found = new List<Found>();
        if (!text.AsSpan().ContainsAnyInRange('0', '9'))
            return found;
        foreach (var m in WardFirst().Matches(text).Concat(PlotFirst().Matches(text)))
        {
            var (ward, n) = (int.Parse(m.Groups["w"].Value), int.Parse(m.Groups["n"].Value));
            var plot = m.Groups["p"].Success;
            if (
                ward is < 1 or > 30
                || n < 1
                || n > (plot ? 60 : 120)
                || found.Exists(f => m.Index < f.At + f.Length && f.At < m.Index + m.Length)
            )
                continue;
            var (from, to) = (m.Index, m.Index + m.Length);
            var near = Nearest(District().Matches(text), from, to);
            var district = near ?? District().Matches(whole).FirstOrDefault();
            if (near is not null)
                (from, to) = Join(text, from, to, near);
            var at = Nearest(Word().Matches(text).Where(w => world(w.Value) is not null), from, to);
            var on = at ?? Word().Matches(whole).FirstOrDefault(w => world(w.Value) is not null);
            if (at is not null)
                (from, to) = Join(text, from, to, at);
            found.Add(
                new Found(
                    from,
                    to - from,
                    new Place(
                        on is null ? "" : world(on.Value)!,
                        NameOf(district),
                        ward,
                        plot ? n : 0,
                        plot ? 0 : n,
                        !plot && (m.Groups["s"].Success || m.Groups["s2"].Success)
                    )
                )
            );
        }

        foreach (Match m in Spot().Matches(text))
        {
            var x = float.Parse(m.Groups["x"].Value, System.Globalization.CultureInfo.InvariantCulture);
            var y = float.Parse(m.Groups["y"].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (x is < 1 or > 44 || y is < 1 or > 44)
                continue;
            found.Add(new Found(m.Index, m.Length, new Place("", "", 0, 0, 0, false, x, y)));
        }

        found.Sort((a, b) => a.At.CompareTo(b.At));
        for (var i = found.Count - 1; i > 0; i--)
            if (found[i].At < found[i - 1].At + found[i - 1].Length)
                found.RemoveAt(i);
        return found;
    }

    private static string NameOf(Match? m) =>
        m is null ? ""
        : m.Groups["Mist"].Success ? Districts[0]
        : m.Groups["Lav"].Success ? Districts[1]
        : m.Groups["Gob"].Success ? Districts[2]
        : m.Groups["Shiro"].Success ? Districts[3]
        : Districts[4];

    private static Match? Nearest(IEnumerable<Match> all, int from, int to) =>
        all.MinBy(m => m.Index >= to ? m.Index - to : Math.Max(0, from - m.Index - m.Length));

    private static (int From, int To) Join(string text, int from, int to, Match m)
    {
        var (a, b) = m.Index >= to ? (to, m.Index) : (m.Index + m.Length, from);
        if (b < a || b - a > 5)
            return (from, to);
        for (var i = a; i < b; i++)
            if (char.IsLetterOrDigit(text[i]))
                return (from, to);
        return (Math.Min(from, m.Index), Math.Max(to, m.Index + m.Length));
    }

    public readonly record struct Found(int At, int Length, Place Place);
}
