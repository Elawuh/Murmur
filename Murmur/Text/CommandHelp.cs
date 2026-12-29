using System.Text.RegularExpressions;

namespace Murmur.Text;

// What a plugin's command takes, as a few steps of words to choose from.
public sealed partial class CommandHelp(IReadOnlyList<CommandHelp.Usage> usages)
{
    private const int Max = 60;
    private const int Wordy = 5;

    public Completer.Result Find(string before)
    {
        var at = before.IndexOf(' ') + 1;
        if (at == 0)
            return Completer.Result.None;
        var found = usages.SelectMany(u => Follow(u, 0, before, at)).ToList();
        if (found.Count == 0)
            return Completer.Result.None;
        var start = found.Max(f => f.At);
        return new(
            start,
            found
                .Where(f => f.At == start)
                .OrderBy(f => f.Rank)
                .Select(f => f.Word)
                .DistinctBy(w => w.Label.ToLowerInvariant())
                .Take(Max)
                .Select(w => new Suggestion(SuggestKind.Option, w.Label, w.Detail, w.Insert))
                .ToList()
        );
    }

    private static IEnumerable<(int At, int Rank, Word Word)> Follow(Usage usage, int step, string before, int at)
    {
        if (step >= usage.Steps.Count)
            return [];
        var typed = before[at..];
        var words = usage.Steps[step]();
        // A finished word moves on to the next step. A finished name may still be the start of a longer one.
        bool More(Word w) => w.Insert.Length > typed.Length || usage.Names(step) || step == usage.Steps.Count - 1;
        var starts = words
            .Where(w => w.Insert.StartsWith(typed, StringComparison.OrdinalIgnoreCase) && More(w))
            .Select(w => (at, 0, w))
            .ToList();
        if (typed.Length > 0 && usage.Names(step))
            starts.AddRange(
                words
                    .Where(w =>
                        !w.Insert.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
                        && w.Insert.Contains(typed, StringComparison.OrdinalIgnoreCase)
                    )
                    .Select(w => (at, 1, w))
            );
        if (starts.Count > 0)
            return starts;
        var done = words.Where(w => typed.StartsWith(w.Insert, StringComparison.OrdinalIgnoreCase)).MaxBy(w => w.Insert.Length);
        return done is null ? [] : Follow(usage, step + 1, before, at + done.Insert.Length);
    }

    // Reads the lines of a help text that show a command: "/name word <value> - what it does".
    public static IReadOnlyList<Usage> Read(string help, IReadOnlyCollection<string> names)
    {
        var found = new List<Usage>();
        foreach (var raw in help.Replace("\\n", "\n").Split('\n'))
        {
            var line = Quoted().Replace(raw.Trim(), "$1 - ").TrimStart('"', '\'', '`', '-', '•', ' ');
            var space = line.IndexOf(' ');
            if (space < 0 || !names.Contains(line[..space], StringComparer.OrdinalIgnoreCase))
                continue;
            var rest = line[space..];
            var split = Explains().Match(rest);
            var detail = split.Success ? rest[(split.Index + split.Length)..].Trim() : "";
            var parts = (split.Success ? rest[..split.Index] : rest)
                .Trim()
                .TrimEnd('"', '\'', '`')
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var fixedOnes = parts
                .TakeWhile((p, i) => !IsValue(p) && !(char.IsUpper(p[0]) && parts.Skip(i).Any(x => x.Contains('@'))))
                .ToList();
            if (fixedOnes.Count == 0 || fixedOnes.Count > Wordy)
                continue;
            var value = string.Join(' ', parts.Skip(fixedOnes.Count));
            foreach (var words in Every(fixedOnes.Select(Choices).ToList()))
                found.Add(new Usage(new Word(words + (value.Length > 0 ? " " : ""), $"{words} {value}".Trim(), detail)));
        }

        return found;
    }

    // Something to fill in, unless it lists plain words: [on|off]
    private static bool IsValue(string part) => part[0] is '<' or '[' or '(' or '"' or '\'' or '{' && !PlainChoice().IsMatch(part);

    // "e|enable" is one word written two ways, "start|stop" is two.
    private static List<string> Choices(string part)
    {
        var all = part.Trim('<', '>', '[', ']').Split('|', StringSplitOptions.RemoveEmptyEntries);
        return all.Where(a => !all.Any(b => b.Length > a.Length && b.StartsWith(a, StringComparison.OrdinalIgnoreCase) && a.Length == 1))
            .ToList();
    }

    private static IEnumerable<string> Every(IReadOnlyList<List<string>> parts) =>
        parts.Aggregate((IEnumerable<string>)[""], (sofar, next) =>
            sofar.SelectMany(s => next.Select(n => s.Length == 0 ? n : s + " " + n))
        );

    // "/name reset" to start over
    [GeneratedRegex("^[\"'`](/[^\"'`]+)[\"'`]")]
    private static partial Regex Quoted();

    [GeneratedRegex(@"\s*(→|->|=>)\s*|\s+[-–—:]\s+|:\s+")]
    private static partial Regex Explains();

    [GeneratedRegex(@"^[<\[]([a-z]+|On|Off)(\|([a-z]+|On|Off))+[>\]]$")]
    private static partial Regex PlainChoice();

    public sealed record Word(string Insert, string Label, string Detail);

    public sealed record Usage(IReadOnlyList<Func<IReadOnlyList<Word>>> Steps, IReadOnlySet<int>? Fills = null)
    {
        public Usage(Word only)
            : this([() => [only]]) { }

        // Names can be found by any part of them.
        public bool Names(int step) => Fills?.Contains(step) == true;
    }
}
