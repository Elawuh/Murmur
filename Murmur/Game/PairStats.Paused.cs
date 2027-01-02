using Murmur.Core;

namespace Murmur.Game;

// Everyone and every syncshell you paused, also from before you connected. Without them here, nobody could be resumed.
public sealed partial class PairStats
{
    private static readonly TimeSpan PausedEvery = TimeSpan.FromSeconds(5),
        APiece = TimeSpan.FromMilliseconds(0.5);

    private readonly HashSet<(string Plugin, string Id)> pausedShells = [];
    private List<SyncPair> allPaused = [];
    private DateTime pausedNext,
        hurry;

    // It can be hundreds of people, so each frame reads a few of them.
    private readonly Queue<(string Plugin, bool Shells)> toRead = new();
    private readonly List<SyncPair> readPaused = [];
    private readonly HashSet<(string Plugin, string Id)> readShells = [];
    private readonly HashSet<string> seen = [];
    private string connected = "";

    public Func<string, List<SyncPair>>? ReadPaused;

    public sealed record Absent(SyncPair Sync, string Name, string World);

    // Not who is in the list of pairs already, and not who is only paused because you prefer the other plugin.
    public IReadOnlyList<Absent> Paused { get; private set; } = [];

    // What you just did takes their server a moment.
    private void Soon()
    {
        next = default;
        hurry = DateTime.UtcNow + PausedEvery;
        StartOver();
    }

    private void StartOver()
    {
        toRead.Clear();
        readPaused.Clear();
        readShells.Clear();
        seen.Clear();
    }

    private void ReadPiece()
    {
        if (toRead.Count == 0)
            return;
        using var _ = SyncInside.Once();
        var (sync, shells) = toRead.Peek();
        if (Connected(sync) != true)
            seen.Clear();
        else if (shells)
            readShells.UnionWith(AllShells(sync).Where(s => s.Paused).Select(s => (s.Plugin, s.Id)));
        else if (ReadPaused is { } read)
            readPaused.AddRange(read(sync));
        else if (!inside.ReadPaused(sync, readPaused, seen, APiece))
            return;
        seen.Clear();
        toRead.Dequeue();
        if (toRead.Count > 0)
            return;
        // The list of syncshells has the paused ones in it.
        if (!pausedShells.SetEquals(readShells))
            next = default;
        pausedShells.Clear();
        pausedShells.UnionWith(readShells);
        allPaused = readPaused.Where(p => !plugin.PreferredSync.Has(p)).ToList();
        StartOver();
        ListPaused();
    }

    private void ReadPausedOnes(List<SyncPair> syncs, DateTime now)
    {
        var up = plugin.People.Syncs.Where(s => Connected(s) == true).ToList();
        if (string.Join(",", up) is var names && names != connected)
            (connected, hurry) = (names, now + PausedEvery);
        if (toRead.Count == 0 && (now >= pausedNext || now < hurry))
        {
            pausedNext = now + PausedEvery;
            foreach (var sync in up)
            {
                toRead.Enqueue((sync, true));
                toRead.Enqueue((sync, false));
            }
            // So that someone who isn't connected any more has nobody in the list.
            if (up.Count == 0)
            {
                pausedShells.Clear();
                allPaused = [];
            }
        }

        RememberNames(syncs);
        ListPaused();
    }

    private void ListPaused()
    {
        var listed = All.SelectMany(p => p.Syncs).Select(s => (s.Plugin, s.Uid)).ToHashSet();
        Paused = allPaused
            .Where(p => !listed.Contains((p.Plugin, p.Uid)) && !WithTheirShell(p))
            .Select(p =>
                met.GetValueOrDefault((p.Plugin, p.Uid)) is { Name: not null } who
                    ? new Absent(p, who.Name, who.World)
                    : new Absent(p, "", "")
            )
            .OrderBy(p => p.Name.Length == 0)
            .ThenBy(p => p.Name.Length > 0 ? p.Name : p.Sync.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // Pausing a syncshell pauses everyone in it, and it is in the list itself.
    private bool WithTheirShell(SyncPair p) =>
        p.Kind != PairKind.Direct && p.ShellIds.Count > 0 && p.ShellIds.All(id => pausedShells.Contains((p.Plugin, id)));

    private void RememberNames(List<SyncPair> syncs)
    {
        var names = plugin.Config.PausedNames;
        var changed = false;
        foreach (var p in allPaused)
            if (met.TryGetValue((p.Plugin, p.Uid), out var who))
                changed |= names.TryAdd($"{p.Plugin}:{p.Uid}", Alts.Key(who.Name, who.World));
        foreach (var s in syncs.Where(s => !s.Paused && s.Address != 0))
            changed |= names.Remove($"{s.Plugin}:{s.Uid}");
        if (changed)
            plugin.SaveQuietly();
    }

    private void ForgetPaused()
    {
        (Paused, allPaused, pausedNext) = ([], [], default);
        pausedShells.Clear();
        StartOver();
    }
}
