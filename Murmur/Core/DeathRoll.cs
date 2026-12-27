using System.Text.RegularExpressions;

namespace Murmur.Core;

public sealed partial class DeathRoll
{
    private readonly List<int> steps = [];
    private DateTime last;

    [GeneratedRegex(@"\d+")]
    private static partial Regex Numbers();

    public static (int Roll, int Max)? Read(string text, string roller)
    {
        var from = roller.Length > 0 ? Math.Max(0, text.IndexOf(roller, StringComparison.Ordinal)) : 0;
        var n = Numbers().Matches(text[from..]);
        if (n.Count is 0 or > 2)
            return null;
        if (!int.TryParse(n[0].Value, out var a))
            return null;
        if (n.Count == 1)
            return (a, 999);
        if (!int.TryParse(n[1].Value, out var b))
            return null;
        // Some languages put the range first. The roll is never above its range.
        return a <= b ? (a, b) : (b, a);
    }

    public int[]? Add(int roll, int max, DateTime at)
    {
        var continues = steps.Count > 0 && max == steps[^1] && at - last < TimeSpan.FromMinutes(5);
        if (!continues)
            steps.Clear();
        steps.Add(roll);
        last = at;
        if (roll != 1 || steps.Count < 3)
        {
            if (roll == 1)
                steps.Clear();
            return null;
        }

        var done = steps.ToArray();
        steps.Clear();
        return done;
    }
}
