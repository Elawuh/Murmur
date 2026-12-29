namespace Murmur.Text;

// What Lifestream takes after /li.
public sealed record Trips(
    IReadOnlyList<Suggestion> Addresses,
    IReadOnlyList<Suggestion> Worlds,
    IReadOnlyList<Suggestion> Places,
    IReadOnlyList<Suggestion> Friends
)
{
    private const int Max = 60;

    private static readonly (string Word, string Detail, string Also)[] Shortcuts =
    [
        ("mb", "Market board", "market"),
        ("auto", "Your estate or apartment", ""),
        ("home", "Your private estate", "house private"),
        ("fc", "Your free company's estate", "free company"),
        ("apt", "Your apartment", "apartment"),
        ("shared", "Your shared estate", ""),
        ("ws", "Your free company's workshop", "workshop"),
        ("inn", "Inn room", ""),
        ("gc", "Your Grand Company", "grand company"),
        ("gc Maelstrom", "Limsa Lominsa", ""),
        ("gc Adder", "Gridania", ""),
        ("gc Flames", "Ul'dah", ""),
        ("gcc", "Company chest at your Grand Company", "chest"),
        ("island", "Island Sanctuary", "sanctuary"),
        ("cosmic", "Cosmic Exploration", "moon ardorum"),
        ("occult", "Occult Crescent, North Horn", "crescent"),
        ("occult s", "Occult Crescent, South Horn", ""),
        ("firmament", "The Firmament", ""),
        ("f", "A friend's estate", "friend"),
        ("stop", "Stop travelling", ""),
    ];

    private static readonly (string Word, string Detail)[] Estates =
    [
        ("f ", "Estate"),
        ("fh ", "Private estate"),
        ("fa ", "Apartment"),
        ("ff ", "Free company estate"),
    ];

    // Where the words after the command start, or 0.
    public static int After(string before)
    {
        foreach (var command in new[] { "/li ", "/lifestream " })
            if (before.StartsWith(command, StringComparison.OrdinalIgnoreCase))
                return command.Length;
        return 0;
    }

    public Completer.Result Find(string before)
    {
        var at = After(before);
        var q = before[at..];
        foreach (var (word, detail) in Estates)
            if (Starts(q, word))
                return new(at + word.Length, Pick(q[word.Length..], [Friends]).Select(f => f with { Detail = detail }).ToList());
        if (Starts(q, "tp "))
            return new(at, Pick(q[3..], [Places]));

        // A world can be followed by a place to go to there.
        if (Worlds.FirstOrDefault(w => Starts(q, w.Label + " ") || Starts(q, w.Label + ",")) is { } world)
        {
            var end = at + world.Label.Length;
            var rest = before[end..].TrimStart(' ', ',');
            var there = Short(rest).Where(s => s.Label is not ("f" or "stop")).ToList();
            return new(end, Pick(rest, [there, rest.Length > 0 ? Places : []]).Select(s => s with { Insert = ", " + s.Insert }).ToList());
        }

        return new(at, Pick(q, [Short(q), Addresses, Worlds, q.Length > 0 ? Places : []]));
    }

    // Shortcuts of two words only show once the first is there.
    private static List<Suggestion> Short(string q) =>
        Shortcuts
            .Where(s => !s.Word.Contains(' ') || Starts(q, s.Word.Split(' ')[0]))
            .Select(s => new Suggestion(SuggestKind.Shortcut, s.Word, s.Detail, s.Word == "f" ? "f " : s.Word))
            .ToList();

    private static List<Suggestion> Pick(string q, IReadOnlyList<Suggestion>[] from) =>
        from.SelectMany(s => s)
            .Select(s => (s, Rank: Rank(s, q)))
            .Where(s => s.Rank < 3)
            .OrderBy(s => s.Rank)
            .Take(Max)
            .Select(s => s.s)
            .ToList();

    private static int Rank(Suggestion s, string q)
    {
        if (Starts(s.Label, q))
            return 0;
        if (s.Label.Contains(" " + q, StringComparison.OrdinalIgnoreCase))
            return 1;
        var also = s.Kind == SuggestKind.Shortcut ? Shortcuts.First(x => x.Word == s.Label).Also : s.Detail;
        return (" " + also).Contains(" " + q, StringComparison.OrdinalIgnoreCase) ? 2 : 3;
    }

    private static bool Starts(string text, string with) => text.StartsWith(with, StringComparison.OrdinalIgnoreCase);
}
