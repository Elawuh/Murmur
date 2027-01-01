namespace Murmur.Core;

public enum EmotePart
{
    Animation,
    Sound,
    Effects,
}

// Which emotes the player's own mods change right now, what of them, and which mods do.
public sealed class ModdedEmotes(Func<Func<Dictionary<uint, ModdedEmotes.Emote>>?> read)
{
    // Both are empty when something changes it but it can't be told what.
    public sealed record Mod(string Name, string Folder);

    public sealed record Change(Mod Mod, EmotePart Part, string Way);

    // Ways has all that the emote has, also those that nothing changes.
    public sealed record Emote(IReadOnlyList<Change> Changes, IReadOnlySet<string> Ways);

    // Now has the ways it would be played in right now.
    public sealed record Seen(IReadOnlyList<Change> Changes, IReadOnlySet<string> Now)
    {
        public bool Applies => Changes.Any(c => Now.Contains(c.Way));
    }

    // One animation of an emote. Events has more of what it starts, when that is a file of its own.
    public sealed record Play(uint Emote, string Way, string File, string? Events);

    private const int MostLines = 8;
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(5),
        Typing = TimeSpan.FromSeconds(30);

    private Dictionary<uint, Emote> found = [];
    private Dictionary<uint, Seen> shown = [];
    private Poses? shownFor;
    private Task<Dictionary<uint, Emote>>? reading;
    private DateTime last;

    public Func<DateTime> Now = () => DateTime.UtcNow;

    // Null when nothing changes that emote.
    public Seen? Of(uint emote) => shown.GetValueOrDefault(emote);

    // True when that is something else now.
    public bool See(Poses now)
    {
        if (shownFor == now)
            return false;
        shownFor = now;
        shown = [];
        foreach (var (id, emote) in found)
        {
            shown[id] = new(emote.Changes, EmoteFiles.Now(id, emote.Ways, now).ToHashSet());
        }

        return true;
    }

    // Reading goes on beside the game, and until it is done it's as it was before. While typing it can be a little older.
    public void Look(bool on, bool typing = false)
    {
        if (!on)
        {
            (found, reading, last, shownFor) = ([], null, default, null);
            return;
        }

        if (reading is not null || Now() - last < (typing ? Typing : Fresh))
            return;
        last = Now();
        if (read() is { } work)
            reading = Task.Run(work);
        else
            (found, shownFor) = ([], null);
    }

    // How many there are, when it just became known.
    public int? Take()
    {
        if (reading is not { IsCompleted: true } done)
            return null;
        reading = null;
        (found, shownFor) = (done.IsCompletedSuccessfully ? done.Result : [], null);
        return found.Count;
    }

    // Got says what each file really is, and starts which sounds and effects are in one.
    public static Dictionary<uint, Emote> Sort(
        IReadOnlyList<Play> plays,
        Func<IReadOnlyList<string>, IReadOnlyList<string>> got,
        Func<string, IReadOnlyList<string>> starts,
        Func<string, bool> exists,
        string mods,
        IReadOnlyDictionary<string, string> names
    )
    {
        var real = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Ask(IEnumerable<string> files)
        {
            var some = files.Where(f => !real.ContainsKey(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (some.Count == 0)
                return;
            var are = got(some);
            for (var i = 0; i < some.Count; i++)
                real[some[i]] = i < are.Count && EmoteFiles.Folder(mods, some[i], are[i]) is not null ? are[i] : some[i];
        }

        Mod? From(string file) =>
            EmoteFiles.Folder(mods, file, real[file]) is not { } folder ? null
            : names.TryGetValue(folder, out var name) ? new Mod(name, folder)
            : new Mod("", "");
        static IEnumerable<string> Both(Play p) => p.Events is { } events ? [p.File, events] : [p.File];

        Ask(plays.SelectMany(Both));
        Ask(plays.SelectMany(Both).Distinct().SelectMany(f => starts(real[f])));
        var all = new Dictionary<uint, List<Change>>();
        foreach (var p in plays)
        {
            void Add(Mod mod, EmotePart part)
            {
                var changes = all.TryGetValue(p.Emote, out var known) ? known : all[p.Emote] = [];
                var change = new Change(mod, part, p.Way);
                if (!changes.Contains(change))
                    changes.Add(change);
            }

            if (From(p.File) is { } moves)
                Add(moves, EmotePart.Animation);
            foreach (var file in Both(p))
            {
                var by = From(file);
                var before = by is null ? [] : starts(file);
                foreach (var start in starts(real[file]))
                    // Either the sound itself is another one, or the animation starts one that it didn't before.
                    if ((From(start) ?? (by is not null && !before.Contains(start) && exists(start) ? by : null)) is { } mod)
                        Add(mod, start.EndsWith(".scd", StringComparison.Ordinal) ? EmotePart.Sound : EmotePart.Effects);
            }
        }

        var ways = plays.ToLookup(p => p.Emote, p => p.Way);
        return all.ToDictionary(x => x.Key, x => new Emote(x.Value, ways[x.Key].ToHashSet()));
    }

    public static IReadOnlyList<Mod> Mods(IReadOnlyList<Change> changes) => [.. changes.Select(c => c.Mod).Distinct()];

    // A piece of a line. Lit is what the emote would do right now.
    public readonly record struct Bit(string Text, bool Lit = false);

    // A line for each mod: its name, and what it changes.
    public static IReadOnlyList<IReadOnlyList<Bit>> Tell(Seen seen)
    {
        var lines = new List<IReadOnlyList<Bit>>();
        var mods = Mods(seen.Changes);
        foreach (var mod in mods.Take(MostLines))
        {
            var line = new List<Bit> { new((mod.Name.Length > 0 ? mod.Name : "Modded") + ": ") };
            // Parts that are changed in the same ways go together.
            var parts = seen
                .Changes.Where(c => c.Mod == mod)
                .GroupBy(c => c.Part)
                .OrderBy(g => g.Key)
                .Select(g => (Part: g.Key.ToString().ToLowerInvariant(), Ways: g.Select(c => c.Way).Distinct().ToList()))
                .GroupBy(x => string.Join('|', x.Ways));
            foreach (var same in parts)
            {
                if (line.Count > 1)
                    line.Add(new(", "));
                line.Add(new(string.Join(", ", same.Select(x => x.Part))));
                line.AddRange(Ways(same.First().Ways, seen.Now));
            }

            lines.Add(line);
        }

        if (mods.Count > MostLines)
            lines.Add([new($"and {mods.Count - MostLines} more")]);
        return lines;
    }

    // Just standing needs no word while you do. Poses are put together: "default pose, 1, 2".
    private static IEnumerable<Bit> Ways(IReadOnlyList<string> ways, IReadOnlySet<string> now)
    {
        if (ways is [EmoteFiles.Standing] && now.Contains(EmoteFiles.Standing))
            yield break;
        var last = "";
        for (var i = 0; i < ways.Count; i++)
        {
            var way = ways[i];
            var cut = way.LastIndexOf(' ');
            var kind =
                way.StartsWith("default ", StringComparison.Ordinal) ? way[8..]
                : cut < 0 ? ""
                : way[..cut];
            yield return new(i == 0 ? " (" : ", ");
            yield return new(kind.Length > 0 && kind == last ? way[(cut + 1)..] : way, now.Contains(way));
            last = kind;
        }

        yield return new(")");
    }
}
