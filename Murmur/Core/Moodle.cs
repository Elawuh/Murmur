using System.Text.RegularExpressions;
using Info = (
    int Version,
    System.Guid Id,
    int Icon,
    string Title,
    string Text,
    string Effect,
    long Length,
    int Type,
    int Stacks,
    int StackSteps,
    uint Modifiers,
    System.Guid Chained,
    int ChainOn,
    string Applier,
    string Dispeller,
    bool Permanent
);

namespace Murmur.Core;

public readonly partial record struct Moodle(uint Icon, string Title, string Text)
{
    private const int MostText = 400,
        MostTitle = 80,
        MostEach = 40;

    public static IReadOnlyList<Moodle> Read(List<Info>? from) =>
        from is null or { Count: 0 }
            ? []
            : from.Where(i => i.Icon > 0)
                .Take(MostEach)
                .Select(i => new Moodle(
                    (uint)(i.Icon + Math.Clamp(i.Stacks, 1, 99) - 1),
                    Clean(i.Title, MostTitle).ReplaceLineEndings(" "),
                    Clean(i.Text, MostText)
                ))
                .ToList();

    public static string Clean(string? text, int most)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        var s = new string(Marks().Replace(text, "").Where(c => c == '\n' || (!char.IsControl(c) && !Mask.InRange(c))).ToArray()).Trim();
        if (s.Length <= most)
            return s;
        return s[..(char.IsHighSurrogate(s[most - 1]) ? most - 1 : most)].TrimEnd() + "…";
    }

    [GeneratedRegex(@"\[/?(?:color|glow)(?:=[0-9a-z]+)?\]|\[/?i\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Marks();
}
