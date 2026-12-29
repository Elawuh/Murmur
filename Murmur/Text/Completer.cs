using Murmur.Core;

namespace Murmur.Text;

public enum SuggestKind
{
    Command,
    Emote,
    Phrase,
    Emoji,
    Player,
    Placeholder,
    Shortcut,
    World,
    Place,
    Address,
    Option,
}

public sealed record Suggestion(SuggestKind Kind, string Label, string Detail, string Insert, PluginIcon? From = null, uint Icon = 0);

public sealed record PluginIcon(string Id, string Name, string? Picture);

public sealed record CommandEntry(string Name, string Detail, bool IsEmote, PluginIcon? From = null, uint Icon = 0);

public sealed class Completer(
    AutoTranslate phrases,
    Func<IReadOnlyList<CommandEntry>> commands,
    Func<IReadOnlyList<(string Name, string World)>> players,
    Func<Trips?>? trips = null,
    Func<string, CommandHelp?>? help = null
)
{
    private const int Max = 60;

    private static readonly (string, string)[] Placeholders =
    [
        ("<t>", "Current target"),
        ("<me>", "Your name"),
        ("<tt>", "Target of target"),
        ("<mo>", "Under the mouse"),
        ("<f>", "Focus target"),
        ("<lt>", "Last target"),
        ("<le>", "Last enemy"),
        ("<r>", "Last to send you a tell"),
        ("<b>", "Companion"),
        ("<hp>", "Your HP"),
        ("<hpp>", "Your HP in percent"),
        ("<mp>", "Your MP"),
        ("<thpp>", "Target's HP in percent"),
        ("<pos>", "Your position"),
        ("<flag>", "Your map flag"),
        ("<item>", "Last linked item"),
        ("<job>", "Your job"),
        ("<class>", "Your job"),
        ("<se.1>", "Sound effect 1 to 16"),
        ("<1>", "Party member 1 to 8"),
        ("<2>", "Party member"),
        ("<3>", "Party member"),
    ];

    public Result Find(string before, bool asked)
    {
        if (before.StartsWith('/') && !before.Contains(' '))
            return Commands(before);

        if (Trips.After(before) > 0 && trips?.Invoke() is { } known)
            return known.Find(before);

        if (before.StartsWith('/') && help?.Invoke(before[..before.IndexOf(' ')])?.Find(before) is { Items.Count: > 0 } options)
            return options;

        if (before.StartsWith("/t ", StringComparison.OrdinalIgnoreCase) || before.StartsWith("/tell ", StringComparison.OrdinalIgnoreCase))
        {
            var at = before.IndexOf(' ') + 1;
            var q = before[at..];
            if (!q.Contains('@') || !q.EndsWith(' '))
                return new(at, Players(q, p => p.World.Length > 0 ? $"{p.Name}@{p.World} " : p.Name + " "));
        }

        var word = before.LastIndexOf(' ') + 1;
        var w = before[word..];

        var colon = before.LastIndexOf(':');
        if (colon >= word && before.Length - colon > 2 && (colon == 0 || !char.IsLetterOrDigit(before[colon - 1])))
        {
            var found = Emoji
                .Search(before[(colon + 1)..].ToLowerInvariant())
                .Take(Max)
                .Select(e => new Suggestion(SuggestKind.Emoji, e.File, $":{e.Name}:", $":{e.Name}: "))
                .ToList();
            if (found.Count > 0)
                return new(colon, found);
        }

        if (w.StartsWith('<'))
            return new(
                word,
                Placeholders
                    .Where(p => p.Item1.StartsWith(w, StringComparison.OrdinalIgnoreCase))
                    .Select(p => new Suggestion(SuggestKind.Placeholder, p.Item1, p.Item2, p.Item1))
                    .ToList()
            );

        if (!asked)
            return Result.None;
        if (before.Trim().Length == 0 || w.Length == 0)
            return new(before.Length, Phrases("").ToList());

        var starts = new List<int> { word };
        for (var i = word - 2; i >= 0 && starts.Count < 4; i--)
            if (i == 0 || before[i - 1] == ' ')
                starts.Add(i);
        for (var k = starts.Count - 1; k > 0; k--)
        {
            if (before[starts[k]..].Contains('»'))
                continue;
            var hits = Phrases(before[starts[k]..])
                .Where(s => s.Label.StartsWith(before[starts[k]..], StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (hits.Count > 0)
                return new(starts[k], hits);
        }

        var all = Players(w, p => p.Name + " ").Take(5).Concat(Phrases(w)).ToList();
        if (w.Length > 1)
            all.AddRange(
                Emoji
                    .Search(w.ToLowerInvariant())
                    .Take(5)
                    .Select(e => new Suggestion(SuggestKind.Emoji, e.File, $":{e.Name}:", $":{e.Name}: "))
            );
        return new(word, all);
    }

    private IEnumerable<Suggestion> Phrases(string q) =>
        phrases.Search(q).DistinctBy(p => p.Text).Take(Max).Select(p => new Suggestion(SuggestKind.Phrase, p.Text, p.Group, p.Token + " "));

    private Result Commands(string q)
    {
        var all = commands();
        return new(
            0,
            all.Where(c => c.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.Name.Length)
                .ThenBy(c => c.Name)
                .Concat(
                    q.Length > 2
                        ? all.Where(c =>
                            !c.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase)
                            && c.Name.Contains(q[1..], StringComparison.OrdinalIgnoreCase)
                        )
                        : []
                )
                .Take(Max)
                .Select(c => new Suggestion(
                    c.IsEmote ? SuggestKind.Emote : SuggestKind.Command,
                    c.Name,
                    c.Detail,
                    c.Name + " ",
                    c.From,
                    c.Icon
                ))
                .ToList()
        );
    }

    private List<Suggestion> Players(string q, Func<(string Name, string World), string> insert) =>
        players()
            .Where(p =>
                p.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) || p.Name.Contains(" " + q, StringComparison.OrdinalIgnoreCase)
            )
            .Take(Max)
            .Select(p => new Suggestion(SuggestKind.Player, p.Name, p.World, insert(p)))
            .ToList();

    public sealed record Result(int Start, IReadOnlyList<Suggestion> Items)
    {
        public static readonly Result None = new(0, []);
    }
}
