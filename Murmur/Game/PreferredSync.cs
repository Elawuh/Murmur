using Murmur.Core;

namespace Murmur.Game;

// For people paired in both sync plugins: they are paused in the one you don't prefer, and resumed once the preferred one no
// longer has them. Only ever resumes who it paused itself, which is why it remembers them.
public sealed class PreferredSync(Plugin plugin)
{
    // Reconnecting is common and short, and walking into a zone takes a moment. Neither should pause or resume anyone.
    private static readonly TimeSpan Steady = TimeSpan.FromSeconds(20),
        Lost = TimeSpan.FromSeconds(10),
        Settles = TimeSpan.FromSeconds(10),
        Loads = TimeSpan.FromSeconds(30),
        Quick = TimeSpan.FromMinutes(1),
        Between = TimeSpan.FromSeconds(0.25);
    private static readonly string[] Both = [SyncInside.Lightless, SyncInside.PlayerSync];

    private readonly List<(string Key, bool Pause)> todo = [];
    private readonly Dictionary<string, DateTime> sent = [];
    private readonly HashSet<string> yours = [];
    private readonly Dictionary<string, int> clashes = [];
    private Dictionary<string, DateTime> lost = [];
    private Dictionary<string, DateTime> seen = [];
    private bool? up;
    private bool picked;
    private DateTime since,
        next;
    public Func<DateTime> Clock = () => DateTime.UtcNow;

    private Dictionary<string, string> Kept => plugin.Config.PausedTwice;

    // With sync pairs switched off nobody is preferred, and whoever is still paused is resumed.
    private string Prefer => plugin.Config.PairTab ? plugin.Config.PreferSync : "";

    public bool Works => Prefer.Length > 0 || Kept.Count > 0;

    public IEnumerable<((string Plugin, string Uid) Pair, (string Name, string World) Who)> Known =>
        Kept.Where(k => IsOwn(k.Key)).Select(k => (Split(k.Key), Alts.Split(k.Value)));

    public bool Has(SyncPair who) => Kept.ContainsKey(Key(who));

    public SyncPair? MainOf(IEnumerable<SyncPair> syncs) => syncs.FirstOrDefault(s => s.Plugin == Prefer);

    // As if it had been paused by itself: it resumes when the preferred one no longer has them.
    public void Keep(SyncPair who, string name, string world)
    {
        yours.Remove(Key(who));
        Kept[Key(who)] = Alts.Key(name, world);
        plugin.SaveQuietly();
    }

    public void Changed()
    {
        (up, picked) = (null, true);
        yours.Clear();
        clashes.Clear();
        lost.Clear();
        todo.RemoveAll(t => t.Pause && Kept.Remove(t.Key));
    }

    // Whoever you pause or resume yourself is left as you want them.
    public void Yours(SyncPair who, bool pause)
    {
        var key = Key(who);
        todo.RemoveAll(t => t.Key == key);
        Kept.Remove(key);
        if (pause)
            yours.Remove(key);
        else
            yours.Add(key);
        plugin.SaveQuietly();
    }

    public void Look(IReadOnlyList<(string Name, string World, List<SyncPair> Syncs)> near)
    {
        if (!Works)
            return;
        var (now, before, stillLost) = (Clock(), Kept.Count, new Dictionary<string, DateTime>());
        seen = near.SelectMany(p => p.Syncs)
            .Where(s => s.Plugin == Prefer && Counts(s))
            .DistinctBy(Key)
            .ToDictionary(Key, s => seen.GetValueOrDefault(Key(s), now));
        var ended = 0;
        foreach (var s in near.SelectMany(p => p.Syncs))
            if (!s.Paused && Has(s) && !Waits(Key(s)) && now - sent.GetValueOrDefault(Key(s)) > Settles)
            {
                Kept.Remove(Key(s));
                yours.Add(Key(s));
                ended++;
            }

        var prefer = Prefer;
        var works = prefer.Length == 0 ? false : plugin.PairStats.Connected(prefer);
        if (works is null)
            return;
        if (works != up)
            (up, since, picked) = (works, picked ? default : now, false);
        var steady = prefer.Length == 0 || now - since >= Steady;
        foreach (var other in Both.Where(b => plugin.PairStats.Connected(b) == true && plugin.PairStats.Self(b).Length > 0))
        {
            if (other == prefer || (works == false && steady))
                foreach (var key in Kept.Keys.Where(k => Split(k).Plugin == other && IsOwn(k)).ToList())
                    Ask(key, false);
            else if (works == true && steady)
                foreach (var (name, world, syncs) in near)
                    // Whoever ZoneSync brings is gone with the zone, and could not be resumed after that.
                    if (syncs.Find(s => s.Plugin == other) is { Kind: not PairKind.Zone } extra)
                        Compare(name, world, syncs.Find(s => s.Plugin == prefer), extra, now, stillLost);
        }

        lost = stillLost;
        if (Kept.Count != before || ended > 0)
            plugin.SaveQuietly();
    }

    private void Compare(string name, string world, SyncPair? main, SyncPair extra, DateTime now, Dictionary<string, DateTime> stillLost)
    {
        var key = Key(extra);
        var here = main is not null && Counts(main);
        if (Kept.ContainsKey(key))
        {
            if (here || Waits(key))
                return;
            var gone = lost.GetValueOrDefault(key, now);
            if (now - gone >= Lost)
            {
                // Another plugin can prefer the other one. Without this, both would pause and resume for ever.
                if (main is { Paused: true } && gone - sent.GetValueOrDefault(key) < Quick)
                    if ((clashes[key] = clashes.GetValueOrDefault(key) + 1) > 1)
                        yours.Add(key);
                Ask(key, false);
            }
            else
                stillLost[key] = gone;
        }
        // Until the preferred one has their mods, the other is all there is. Someone without any never gets a size.
        else if (here && (main!.Cost is not null || now - seen[Key(main)] >= Loads) && extra is { Paused: false, Address: not 0 })
            if (!yours.Contains(key))
            {
                Kept[key] = Alts.Key(name, world);
                Ask(key, true);
            }
    }

    private bool Counts(SyncPair s) => s is { Paused: false, Address: not 0 } && (s.Kind != PairKind.Zone || plugin.Config.PreferZone);

    private bool Waits(string key) => todo.Exists(t => t.Key == key);

    private void Ask(string key, bool pause)
    {
        if (!Waits(key))
            todo.Add((key, pause));
    }

    // One after the other, so that a full room is no flood for their server.
    public void Update()
    {
        if (todo.Count == 0 || Clock() < next)
            return;
        next = Clock() + Between;
        var (key, pause) = todo[0];
        todo.RemoveAt(0);
        var (sync, uid) = Split(key);
        var connected = plugin.PairStats.Connected(sync) == true && IsOwn(key);
        if (connected)
            sent[key] = Clock();
        var done = connected && plugin.PairStats.Send(new SyncPair(sync, uid, PairKind.Direct, []), pause);
        // Someone who can't be resumed while connected is no longer paired.
        if (pause ? !done : connected)
            Kept.Remove(key);
        if (pause && connected && !done)
            yours.Add(key);
        if (todo.Count > 0)
            return;
        Svc.Log.Info("Preferred sync: {Count} paused in the other one", Kept.Count);
        plugin.SaveQuietly();
    }

    // With your own ID in it: another character of yours can have another one, with other pairs and pauses.
    private string Key(SyncPair s) => $"{s.Plugin}:{plugin.PairStats.Self(s.Plugin)}:{s.Uid}";

    private bool IsOwn(string key) => key.Split(':') is [var sync, var self, _] && plugin.PairStats.Self(sync) == self;

    private static (string Plugin, string Uid) Split(string key) => key.Split(':') is [var sync, _, var uid] ? (sync, uid) : (key, "");
}
