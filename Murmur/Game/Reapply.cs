using Murmur.Core;

namespace Murmur.Game;

// A sync plugin that lets go of someone puts them back to plain. The other one doesn't notice that its mods went with it, so it
// is told to put them on again, like "Reapply last data" in its own menu.
public sealed class Reapply(Plugin plugin)
{
    private static readonly TimeSpan Cleans = TimeSpan.FromSeconds(4),
        Between = TimeSpan.FromSeconds(0.25);

    private readonly Dictionary<(string Name, string World), DateTime> due = [];
    private Dictionary<(string Name, string World), List<SyncPair>> on = [];
    private bool looked;
    private DateTime next;

    public void Look(IReadOnlyList<(string Name, string World, List<SyncPair> Syncs)> near)
    {
        var now = near.DistinctBy(p => (p.Name, p.World)).ToDictionary(p => (p.Name, p.World), p => p.Syncs.FindAll(IsOn));
        foreach (var (name, world, syncs) in near)
        {
            var who = (name, world);
            var (before, left) = (on.GetValueOrDefault(who, []), now[who]);
            var stopped = looked
                ? before.Exists(b => !left.Exists(s => s.Plugin == b.Plugin))
                : syncs.Exists(s => s.Paused && plugin.PreferredSync.Has(s));
            if (left.Count == 0 || before.Count < left.Count && looked)
                due.Remove(who);
            else if (stopped)
                due[who] = plugin.PreferredSync.Clock() + Cleans;
        }

        foreach (var gone in due.Keys.Where(k => !now.ContainsKey(k)).ToList())
            due.Remove(gone);
        (on, looked) = (now, true);
    }

    public void Update()
    {
        var now = plugin.PreferredSync.Clock();
        if (due.Count == 0 || now < next)
            return;
        var first = due.MinBy(d => d.Value);
        if (first.Value > now)
            return;
        next = now + Between;
        due.Remove(first.Key);
        foreach (var s in on.GetValueOrDefault(first.Key, []))
            plugin.PairStats.Reapply(s);
    }

    public void Clear()
    {
        due.Clear();
        on.Clear();
    }

    public static bool IsOn(SyncPair s) => s is { Paused: false, Address: not 0 };
}
