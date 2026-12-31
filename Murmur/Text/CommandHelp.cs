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
            var line = Aside().Replace(Quoted().Replace(raw.Trim(), "$1 - ").TrimStart('"', '\'', '`', '-', '•', ' '), "");
            var space = line.IndexOf(' ');
            var own = space > 0 && names.Contains(line[..space], StringComparer.OrdinalIgnoreCase);
            var rest = own ? line[space..] : "";
            if (!own || names.Any(n => rest.Contains(n + " ", StringComparison.OrdinalIgnoreCase) && !Explains().IsMatch(rest)))
            {
                found.AddRange(InSentence(line, names));
                continue;
            }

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

    // "Subcommands: /name on, /name off", or "/name on starts it, and /name off stops it."
    private static IEnumerable<Usage> InSentence(string line, IReadOnlyCollection<string> names)
    {
        var all = string.Join('|', names.Select(Regex.Escape));
        foreach (
            Match m in Regex.Matches(
                line,
                $@"(?<![\w/])(?:{all}) (?<word>[a-z][\w|-]*)(?<rest>(?:(?!\s(?:and|or)\s+/)[^,.;)\n])*)",
                RegexOptions.IgnoreCase
            )
        )
        {
            var (word, rest) = (m.Groups["word"].Value, m.Groups["rest"].Value.Trim().Trim('"', '\'', '`'));
            if (Joins().Match(rest) is { Success: true } next)
                rest = rest[..next.Index].Trim();
            // "/name opens the window" has no option in it. "/name log copies it" does.
            if (rest.Length > 0 && (word.EndsWith('s') || !Does().IsMatch(rest) || NoOption().IsMatch(word)))
                continue;
            if (rest.Length == 0 && NoOption().IsMatch(word))
                continue;
            foreach (var one in Choices(word))
                yield return new Usage(new Word(one, one, rest));
        }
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

    // "(or /nm)"
    [GeneratedRegex(@"\s*\(or [^)]*\)")]
    private static partial Regex Aside();

    [GeneratedRegex(@"(^|\s)(and|or)(\s+/|\s*$)")]
    private static partial Regex Joins();

    [GeneratedRegex(@"^[a-z]+s\b")]
    private static partial Regex Does();

    [GeneratedRegex("^(to|for|in|and|or|is|if|as|with|will|can|by|from|again|then|also|command|window)$", RegexOptions.IgnoreCase)]
    private static partial Regex NoOption();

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
