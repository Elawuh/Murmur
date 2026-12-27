using System.Text.RegularExpressions;

namespace Murmur.Core;

public sealed partial class EmoteGroup
{
    private readonly string by;
    private readonly List<string> texts = [];

    public string Before { get; private set; } = "";
    public string After { get; private set; } = "";
    public List<string> Targets { get; private set; } = [];
    public int Count { get; private set; }

    private EmoteGroup(string by) => this.by = by;

    [GeneratedRegex(@"\s*(?:'s(?!\p{L})|[\p{L}\p{N}@\-]+(?:'(?!s(?!\p{L}))[\p{L}\p{N}@\-]+)*|\S)")]
    private static partial Regex Word();

    public static EmoteGroup? Of(string by, string first, string second)
    {
        var g = new EmoteGroup(by) { Count = 1 };
        g.texts.Add(first);
        return g.Add(second) ? g : null;
    }

    public bool Add(string text)
    {
        if (!texts.Contains(text))
        {
            texts.Add(text);
            if (!Split())
            {
                texts.RemoveAt(texts.Count - 1);
                return false;
            }
        }

        Count++;
        return true;
    }

    private bool Split()
    {
        var lines = texts.Select(t => Word().Matches(t).Select(m => m.Value).ToArray()).ToList();
        var one = lines[0];
        var least = lines.Min(l => l.Length);
        int head = 0,
            tail = 0;
        while (head < least && lines.TrueForAll(l => l[head] == one[head]))
            head++;
        while (tail < least - head && lines.TrueForAll(l => l[^(tail + 1)] == one[^(tail + 1)]))
            tail++;

        var subject = texts[0].StartsWith(by, StringComparison.Ordinal) ? Word().Matches(by).Count : 1;
        while (tail > 0 && IsName(one[^tail]))
            tail--;
        while (head > subject + 1 && IsName(one[head - 1]))
            head--;
        if (head <= subject)
            return false;

        var who = lines.Select(l => string.Concat(l[head..^tail]).Trim()).ToList();
        if (!who.TrueForAll(IsSomeone))
            return false;
        Before = string.Concat(one[..head]);
        After = string.Concat(one[^tail..]);
        Targets = who.Distinct().OrderBy(w => IsYou(w) ? 0 : 1).ToList();
        return true;
    }

    private static bool IsName(string word) => word.Trim() is { Length: > 0 } w && char.IsUpper(w[0]);

    public static bool IsYou(string who) => who.Equals("you", StringComparison.OrdinalIgnoreCase);

    public static bool IsPlayer(string who) => IsName(who) && !IsYou(who);

    private static bool IsSomeone(string who) =>
        who.Length > 0 && who.Count(c => c == ' ') < 4 && (IsName(who) || IsYou(who) || who.StartsWith("the ", StringComparison.Ordinal));

    public int Shown(bool all) => all || Targets.Count <= 3 ? Targets.Count : 2;

    public string Text(bool all = true)
    {
        var n = Shown(all);
        var rest = Targets.Count - n;
        var names =
            rest > 0 ? string.Join(", ", Targets.Take(n)) + $" and {rest} others"
            : n == 1 ? Targets[0]
            : string.Join(", ", Targets.Take(n - 1)) + " and " + Targets[n - 1];
        return $"{Before} {names}{After}";
    }
}
