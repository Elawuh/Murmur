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

public sealed record Suggestion(SuggestKind Kind, string Label, string Detail, string Insert, PluginIcon? From = null, uint Icon = 0)
{
    public bool Kept { get; init; }
}

public sealed record PluginIcon(string Id, string Name, string? Picture);

public sealed record CommandEntry(string Name, string Detail, bool IsEmote, PluginIcon? From = null, uint Icon = 0);

public sealed class Completer(
    AutoTranslate phrases,
    Func<IReadOnlyList<CommandEntry>> commands,
    Func<IReadOnlyList<(string Name, string World)>> players,
    Func<Trips?>? trips = null,
    Func<string, CommandHelp?>? help = null,
    Func<string, Completer.Result?>? abilities = null,
    Func<SuggestKind, string, bool>? favourite = null,
    Func<string, string, string>? nicknames = null
)
{
    private const int Max = 60;

    public Result Find(string before, bool asked)
    {
        if (before.StartsWith('/') && !before.Contains(' '))
            return Commands(before);

        if (Trips.After(before) > 0 && trips?.Invoke() is { } known)
            return known.Find(before);

        if (before.StartsWith('/') && abilities?.Invoke(before) is { Items.Count: > 0 } used)
            return used;

        if (before.StartsWith('/') && help?.Invoke(before[..before.IndexOf(' ')])?.Find(before) is { Items.Count: > 0 } options)
            return options;

        if (before.Contains(' ') && CommandParser.Split(before).Command == "t")
        {
            var at = before.IndexOf(' ') + 1;
            var q = before[at..];
            if (!q.StartsWith('<') && (!q.Contains('@') || !q.EndsWith(' ')))
                return new(at, Players(q, p => p.World.Length > 0 ? $"{p.Name}@{p.World} " : p.Name + " "));
        }

        var word = before.LastIndexOf(' ') + 1;
        var w = before[word..];

        var colon = before.LastIndexOf(':');
        if (colon >= word && before.Length - colon > 2 && (colon == 0 || !char.IsLetterOrDigit(before[colon - 1])))
        {
            var found = Faces(before[(colon + 1)..].ToLowerInvariant()).Take(Max).ToList();
            if (found.Count > 0)
                return new(colon, found);
        }

        if (w.StartsWith('<'))
            return new(
                word,
                Placeholders
                    .All.Where(p => p.Sign.StartsWith(w, StringComparison.OrdinalIgnoreCase))
                    .Select(p => new Suggestion(SuggestKind.Placeholder, p.Sign, p.Detail, p.Sign))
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
            all.AddRange(Faces(w.ToLowerInvariant()).Take(5));
        return new(word, all);
    }

    private bool Kept(SuggestKind kind, string what) => favourite?.Invoke(kind, what) == true;

    // What was typed in full first, then favourites.
    private static int Rank(string name, string typed, bool kept) =>
        name.Equals(typed, StringComparison.OrdinalIgnoreCase) ? 0
        : kept ? 1
        : 2;

    private IEnumerable<Suggestion> Faces(string q) =>
        Emoji
            .Search(q)
            .Select(e => new Suggestion(SuggestKind.Emoji, e.File, $":{e.Name}:", $":{e.Name}: ")
            {
                Kept = Kept(SuggestKind.Emoji, e.Name),
            })
            .OrderBy(s => Rank(s.Detail.Trim(':'), q, s.Kept));

    private IEnumerable<Suggestion> Phrases(string q) =>
        phrases
            .Search(q)
            .DistinctBy(p => p.Text)
            .Select(p => new Suggestion(SuggestKind.Phrase, p.Text, p.Group, p.Token + " ") { Kept = Kept(SuggestKind.Phrase, p.Text) })
            .OrderBy(s => Rank(s.Label, q, s.Kept))
            .Take(Max);

    private Result Commands(string q)
    {
        var all = commands();
        bool Favourite(CommandEntry c) => Kept(c.IsEmote ? SuggestKind.Emote : SuggestKind.Command, c.Name);
        return new(
            0,
            all.Where(c => c.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => Rank(c.Name, q, Favourite(c)))
                .ThenBy(c => c.Name.Length)
                .ThenBy(c => c.Name)
                .Concat(
                    q.Length > 2
                        ? all.Where(c =>
                                !c.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase)
                                && c.Name.Contains(q[1..], StringComparison.OrdinalIgnoreCase)
                            )
                            .OrderByDescending(Favourite)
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
                )
                {
                    Kept = Favourite(c),
                })
                .ToList()
        );
    }

    private List<Suggestion> Players(string q, Func<(string Name, string World), string> insert) =>
        players()
            .Select(p => (Who: p, Nickname: nicknames?.Invoke(p.Name, p.World) ?? ""))
            .Where(p => Starts(p.Who.Name, q) || (p.Nickname.Length > 0 && Starts(p.Nickname, q)))
            .Take(Max)
            .Select(p => new Suggestion(
                SuggestKind.Player,
                p.Who.Name,
                string.Join(" · ", new[] { p.Nickname, p.Who.World }.Where(x => x.Length > 0)),
                insert(p.Who)
            ))
            .ToList();

    private static bool Starts(string name, string q) =>
        name.StartsWith(q, StringComparison.OrdinalIgnoreCase) || name.Contains(" " + q, StringComparison.OrdinalIgnoreCase);

    public sealed record Result(int Start, IReadOnlyList<Suggestion> Items)
    {
        public static readonly Result None = new(0, []);
    }
}
