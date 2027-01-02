using System.Collections.Concurrent;
using System.Diagnostics;
using Murmur.Core;

namespace Murmur.Game;

public sealed partial class PairStats(Plugin plugin) : IDisposable
{
    private const int AtOnce = 4,
        MostModels = 5000;
    private static readonly TimeSpan Old = TimeSpan.FromSeconds(3),
        Linger = TimeSpan.FromSeconds(1);

    public readonly ModWatch Mods = new();
    private readonly Reapply again = new(plugin);
    public TimeSpan Between = TimeSpan.FromSeconds(0.5),
        Quiet = TimeSpan.FromSeconds(3);
    private readonly SyncInside inside = new();
    private readonly Dictionary<(string Plugin, string Uid), (string Name, string World)> met = [];
    private readonly Dictionary<(string Name, string World), (DateTime At, List<LoadedFile>? Files)> known = [];
    private readonly Dictionary<(string Name, string World), DateTime> wants = [];
    private readonly ConcurrentDictionary<string, (long Bytes, long Triangles)> models = [];
    private readonly HashSet<string> asked = [];
    private readonly HashSet<(string Plugin, string Id)> put = [];
    private readonly CancellationTokenSource stop = new();
    private readonly Dictionary<string, string> states = [];
    private readonly Dictionary<string, string> selves = [];
    private Task reading = Task.CompletedTask;
    private DateTime next;
    public readonly Pace Pace = new();
    private DateTime? refresh;
    private bool off,
        warned,
        busy;

    public Func<nint, List<LoadedFile>?> Read = LoadedFiles.Read;
    public Func<string, (long Bytes, long Triangles)> ReadModel = FromDisk;
    public Func<Func<string, string, bool>, List<SyncPair>>? ReadSyncs;
    public Func<IReadOnlyCollection<(string Plugin, string Id)>, List<SyncShell>>? ReadShells;
    public Func<Broadcasts>? ReadBroadcasts;
    public Func<string, string>? ReadState;
    public Func<string, string>? ReadSelf;
    public Func<SyncPair, bool>? SendReapply;
    public Func<SyncPair, bool>? SendCycle;
    public Func<string, nint, bool>? SendRequest;
    public Func<Finder, bool>? SendFinderProfile;
    public Func<string, bool>? SendOpenShells;
    public Func<string, bool>? SendOpenWindow;
    public Func<string, bool, bool>? SendConnect;
    public Func<string, List<SyncShell>>? ReadAllShells;
    public Func<SyncPair, bool, bool>? SendPause;
    public Func<SyncShell, bool, bool>? SendPauseShell;
    public Func<SyncPair, bool>? SendProfile;
    public Func<SyncPair, PairParts, bool, bool>? SendSwitch;

    public IReadOnlyList<Pair> All { get; private set; } = [];

    // Those with someone around, and the paused ones, so that they can be resumed.
    public IReadOnlyList<SyncShell> Shells { get; private set; } = [];

    public ModCost Total { get; private set; }

    public int Count { get; private set; }

    public Broadcasts Nearby { get; private set; } = Broadcasts.None;

    public void OnNotice(string text)
    {
        if (SyncState.Refresh(text) is { } left)
            refresh = DateTime.UtcNow + left;
    }

    public List<string> Notes =>
        plugin
            .People.Syncs.Select(p =>
                SyncState.Note(p, states.GetValueOrDefault(p, ""), p == SyncInside.PlayerSync ? refresh : null, DateTime.UtcNow)
            )
            .Where(n => n.Length > 0)
            .ToList();

    public List<string> Doubles =>
        All.SelectMany(p => p.Syncs)
            .Where(s => s.Paused && plugin.PreferredSync.Has(s))
            .GroupBy(s => s.Plugin)
            .Select(g => $"{g.Count()} paused in {g.Key}")
            .ToList();

    public int CountIn(string sync) =>
        All.Count(p => p.Syncs.Count > 0 ? p.Syncs.Any(s => s.Plugin == sync) : plugin.People.SyncedBy(p.Name, p.World).Contains(sync));

    public bool IsFinder(string name, string world) => Nearby.Finders.Any(f => f.Name == name && (f.World == world || f.World == ""));

    public Pair? Of(string name, string world) => All.FirstOrDefault(p => p.Name == name && p.World == world);

    public Pair? Want(string name, string world)
    {
        wants[(name, world)] = DateTime.UtcNow + Linger;
        return Of(name, world);
    }

    public string Self(string sync) => selves.GetValueOrDefault(sync, "");

    // Null while that can't be told.
    public bool? Connected(string sync) =>
        !plugin.People.Syncs.Contains(sync) ? false
        : states.GetValueOrDefault(sync, "") is { Length: > 0 } state ? state == "Connected"
        : null;

    public bool Connecting(string sync) => SyncState.Busy(states.GetValueOrDefault(sync, ""));

    public bool Connect(string sync, bool on)
    {
        Soon();
        return (SendConnect ?? inside.Connect)(sync, on);
    }

    public List<SyncShell> AllShells(string sync) =>
        [.. (ReadAllShells ?? inside.AllShells)(sync).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];

    public bool Pause(SyncPair who, bool pause)
    {
        plugin.PreferredSync.Yours(who, pause);
        return Send(who, pause);
    }

    // Everywhere at once. Resuming someone in both only takes the preferred one.
    public void Pause(Pair who, bool pause)
    {
        var main = plugin.PreferredSync.MainOf(who.Syncs);
        foreach (var s in who.Syncs)
            if (!pause && main is not null && s != main)
                plugin.PreferredSync.Keep(s, who.Name, who.World);
            else if (s.Paused != pause)
                Pause(s, pause);
            else if (pause)
                plugin.PreferredSync.Yours(s, true);
    }

    public bool Send(SyncPair who, bool pause)
    {
        Soon();
        return (SendPause ?? inside.Pause)(who, pause);
    }

    public bool Pause(SyncShell which, bool pause)
    {
        Soon();
        if (pause)
            put.Add((which.Plugin, which.Id));
        else
            put.Remove((which.Plugin, which.Id));
        return (SendPauseShell ?? inside.Pause)(which, pause);
    }

    // For someone in both plugins, both are switched: either one could still bring the mod back.
    public void Switch(Pair who, PairParts part)
    {
        Soon();
        var off = !who.Off.HasFlag(part);
        foreach (var s in who.Syncs.Where(s => s.Off.HasFlag(part) != off))
            (SendSwitch ?? inside.Switch)(s, part, off);
    }

    public bool Cycle(SyncPair who) => (SendCycle ?? inside.Cycle)(who);

    // The sync plugins where someone isn't a direct pair yet.
    public List<string> CanAsk(string name, string world)
    {
        var (has, paired) = (Of(name, world)?.Syncs ?? [], plugin.People.SyncedBy(name, world));
        return plugin
            .People.Syncs.Where(s => Connected(s) == true)
            .Where(s => has.FirstOrDefault(p => p.Plugin == s) is { } p ? p.Kind != PairKind.Direct : !paired.Contains(s))
            .ToList();
    }

    public bool AskToPair(string sync, nint player) => (SendRequest ?? inside.AskToPair)(sync, player);

    public bool Reapply(SyncPair who) => (SendReapply ?? inside.Reapply)(who);

    public bool OpenProfile(Finder who) => (SendFinderProfile ?? inside.OpenProfile)(who);

    public bool OpenShells(string plugin) => (SendOpenShells ?? inside.OpenShells)(plugin);

    public bool OpenWindow(string plugin) => (SendOpenWindow ?? inside.OpenWindow)(plugin);

    public bool OpenProfile(SyncPair who) => (SendProfile ?? inside.OpenProfile)(who);

    // Shown is whether the side tabs are on the screen, and all whether the list of pairs is open.
    public void Update(bool on, bool shown, bool all)
    {
        inside.Effects = plugin.Config is { PairEffects: true, PairTab: true };
        Mods.Update(on && inside.Effects);
        var now = DateTime.UtcNow;
        if (!on)
        {
            if (!off)
                Clear();
            off = true;
            LetGo(now);
            return;
        }
        off = false;
        if (wants.Count > 0)
            foreach (var (who, until) in wants.ToList())
                if (until < now)
                    wants.Remove(who);
        plugin.PreferredSync.Update();
        again.Update();
        var open = all || wants.Count > 0;
        if (!open && All.Count > 0)
            Forget();
        if ((!open && !shown && !plugin.PreferredSync.Works) || (now < next && (busy || !open)))
        {
            if (open)
                ReadPiece();
            return;
        }
        (next, busy) = (now + (open ? Between : Quiet), open);
        var from = Stopwatch.GetTimestamp();
        try
        {
            Look(open, now);
            next += Pace.Rest(Stopwatch.GetElapsedTime(from), next - now);
        }
        catch (Exception e)
        {
            Forget();
            if (!warned)
                Svc.Log.Warning(e, "Could not measure your pairs. Further failures are not logged.");
            warned = true;
        }
    }

    // All that is left to do when it is switched off: resume who was paused for the preferred sync.
    private void LetGo(DateTime now)
    {
        if (plugin.Config.PairTab || !plugin.PreferredSync.Works || !plugin.Side.ReadsPairs || plugin.Character.Length == 0)
            return;
        plugin.PreferredSync.Update();
        if (now < next)
            return;
        next = now + Quiet;
        try
        {
            using var _ = SyncInside.Once();
            ReadStates();
            plugin.PreferredSync.Look([]);
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not resume who was paused. Further failures are not logged.");
            warned = true;
        }
    }

    // The addresses are only good for this frame, so they are read and used right here.
    private void Look(bool open, DateTime now)
    {
        using var _ = SyncInside.Once();
        var steps = new List<(string What, long At)> { ("", Stopwatch.GetTimestamp()) };
        void Step(string what) => steps.Add((what, Stopwatch.GetTimestamp()));
        inside.Notes = open;
        foreach (var (pair, who) in plugin.PreferredSync.Known)
            met.TryAdd(pair, who);
        foreach (var (key, who) in plugin.Config.PausedNames)
            if (key.Split(':') is [var sync, var uid])
                met.TryAdd((sync, uid), Alts.Split(who));
        // Someone who is paused counts as gone, so only who they were before tells that they are still here.
        var syncs = (ReadSyncs ?? inside.Read)((plugin, uid) => met.ContainsKey((plugin, uid)));
        Step($"read {inside.Took}");
        var near = plugin.People.ReadNearby().DistinctBy(p => (p.Name, p.World)).ToList();
        var pairs = new List<(nint Address, string Name, string World, List<SyncPair> Syncs)>();
        foreach (var (address, name, world) in near)
        {
            foreach (var s in syncs.Where(s => s.Address == address && !s.Paused))
                met[(s.Plugin, s.Uid)] = (name, world);
            var theirs = syncs.Where(s => met.GetValueOrDefault((s.Plugin, s.Uid)) == (name, world)).ToList();
            if (theirs.Count > 0 || plugin.People.SyncedBy(name, world).Length > 0)
                pairs.Add((address, name, world, theirs));
        }

        Count = pairs.Count;
        Step("matched");
        ReadBroadcastsNearby();
        Step("broadcasts");
        ReadStates();
        Step("states");
        var people = pairs.ConvertAll(p => (p.Name, p.World, p.Syncs));
        plugin.PreferredSync.Look(people);
        again.Look(people);
        var utc = DateTime.UtcNow;
        var effects = inside.Effects;
        var glowing = open && effects ? Mods.Glowing(pairs.ConvertAll(p => p.Address)) : [];
        var moved = pairs.ConvertAll(p =>
            effects
                ? Mods.Of(
                    p.Address,
                    p.Name + "@" + p.World,
                    p.Syncs.SelectMany(s => s.Animations).ToList(),
                    glowing.Contains(p.Address),
                    utc
                )
                : default
        );
        Mods.Prune(utc);
        Step("effects");
        if (!open)
        {
            Tell(steps);
            return;
        }
        Measure(
            pairs.Where(p => p.Syncs.TrueForAll(s => s.Cost is null && !s.Paused)).Select(p => (p.Address, (p.Name, p.World))).ToList(),
            now
        );
        ReadModels();
        Step("sizes");
        All = pairs
            .Zip(moved)
            .Select(x => (P: x.First, M: x.Second))
            .Select(x => new Pair(x.P.Name, x.P.World, CostOf(x.P.Syncs) ?? Measured((x.P.Name, x.P.World)), x.P.Syncs)
            {
                Animation = x.M.Animation,
                Vfx = x.M.Vfx,
            })
            .ToList();
        ReadPausedOnes(syncs, now);
        Step("paused");
        var here = pairs
            .SelectMany(p => p.Syncs)
            .SelectMany(s => s.ShellIds.Select(id => (s.Plugin, Id: id)))
            .GroupBy(s => s)
            .ToDictionary(g => g.Key, g => g.Count());
        Shells = plugin.Config.PairShells
            ? (ReadShells ?? inside.ReadShells)([.. here.Keys.Union(put).Union(pausedShells)])
                .Select(s => s with { Here = here.GetValueOrDefault((s.Plugin, s.Id)) })
                .Where(s => s.Here > 0 || s.Paused)
                .OrderByDescending(s => s.Here)
                .ThenBy(s => s.Name)
                .ToList()
            : [];
        // Several people can wear the same file, which is loaded once.
        Total = pairs.Aggregate(Sum(Files.DistinctBy(f => f.Name)), (sum, p) => sum + (CostOf(p.Syncs) ?? default));
        Step("list");
        Tell(steps);
    }

    private void Tell(List<(string What, long At)> steps)
    {
        if (Stopwatch.GetElapsedTime(steps[0].At).TotalMilliseconds < 2)
            return;
        plugin.Cost.Note(
            "pairs: "
                + string.Join(
                    ", ",
                    steps
                        .Zip(steps.Skip(1))
                        .Select(s => $"{s.Second.What} {Stopwatch.GetElapsedTime(s.First.At, s.Second.At).TotalMilliseconds:0.0}")
                )
        );
    }

    private void ReadBroadcastsNearby()
    {
        var found = plugin.Config.Broadcasts ? (ReadBroadcasts ?? inside.ReadBroadcasts)() : Broadcasts.None;
        Nearby = found with { Finders = found.Finders.Where(f => f.Name != plugin.PlayerName).ToList() };
    }

    private void ReadStates()
    {
        foreach (var name in plugin.People.Syncs)
        {
            states[name] = (ReadState ?? inside.State)(name);
            if (plugin.PreferredSync.Works && Connected(name) == true)
                selves[name] = (ReadSelf ?? inside.Self)(name);
        }
        if (states.GetValueOrDefault(SyncInside.PlayerSync, "") is not ("" or "Connected"))
            refresh = null;
    }

    private static ModCost? CostOf(List<SyncPair> syncs) =>
        syncs.Where(s => s.Cost is not null).OrderByDescending(s => s.Cost!.Value.Memory).FirstOrDefault()?.Cost;

    private ModCost? Measured((string, string) who) =>
        known.GetValueOrDefault(who).Files is { } files && files.TrueForAll(IsRead) ? Sum(files) : null;

    private void Measure(List<(nint Address, (string, string) Key)> who, DateTime now)
    {
        foreach (var gone in known.Keys.Except(who.Select(p => p.Key)).ToList())
            known.Remove(gone);
        foreach (
            var p in who.Where(p => now - known.GetValueOrDefault(p.Key).At >= Old)
                .OrderBy(p => known.GetValueOrDefault(p.Key).At)
                .Take(AtOnce)
                .ToList()
        )
            known[p.Key] = (now, Read(p.Address) ?? known.GetValueOrDefault(p.Key).Files);
    }

    private IEnumerable<LoadedFile> Files => known.Values.SelectMany(k => k.Files ?? []);

    private bool IsRead(LoadedFile f) => !f.Model || models.ContainsKey(f.Name);

    private ModCost Sum(IEnumerable<LoadedFile> files) => files.Aggregate(default(ModCost), (sum, f) => sum + Cost(f));

    private ModCost Cost(LoadedFile f)
    {
        if (!f.Model)
            return new ModCost(f.Bytes, 0, 0, 1);
        var m = models.GetValueOrDefault(f.Name);
        return new ModCost(0, m.Bytes, m.Triangles, 1);
    }

    private void ReadModels()
    {
        if (!reading.IsCompleted)
            return;
        if (models.Count > MostModels)
        {
            models.Clear();
            asked.Clear();
        }
        var todo = Files.Where(f => f.Model && asked.Add(f.Name)).Select(f => f.Name).ToList();
        if (todo.Count == 0)
            return;
        var token = stop.Token;
        reading = Task.Run(() =>
        {
            foreach (var name in todo)
            {
                if (token.IsCancellationRequested)
                    return;
                try
                {
                    models[name] = ReadModel(ModCost.FileOnDisk(name)!);
                }
                catch (Exception)
                {
                    // Gone or locked: a sync plugin may have just replaced it.
                    models[name] = default;
                }
            }
        });
    }

    private static (long, long) FromDisk(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
        Span<byte> head = stackalloc byte[ModCost.ModelHeader];
        file.ReadExactly(head);
        return ModCost.ReadModel(head);
    }

    private void Forget()
    {
        known.Clear();
        All = [];
        Shells = [];
        ForgetPaused();
        Total = default;
    }

    public void Clear()
    {
        Forget();
        Count = 0;
        Nearby = Broadcasts.None;
        met.Clear();
        again.Clear();
        inside.Clear();
    }

    public void Dispose()
    {
        Mods.Dispose();
        stop.Cancel();
        try
        {
            reading.Wait(500);
        }
        catch (AggregateException) { }
        stop.Dispose();
    }

    // Cost is missing until everything has been read.
    public sealed record Pair(string Name, string World, ModCost? Cost, IReadOnlyList<SyncPair> Syncs)
    {
        public Heard? Animation { get; init; }
        public Heard? Vfx { get; init; }

        // Worked out once, because the list shows them every frame.
        public PairParts Off { get; } =
            Syncs.Aggregate(
                PairParts.Animations | PairParts.Vfx | PairParts.Sounds,
                (all, s) => all & s.Off,
                all => Syncs.Count == 0 ? PairParts.None : all
            );

        public bool Paused { get; } = Syncs.Count > 0 && Syncs.All(s => s.Paused);

        public Heard? Sound { get; } =
            Syncs.Where(s => s.Sound is not null).OrderByDescending(s => s.Sound!.Value.Last).FirstOrDefault()?.Sound;

        public PairKind? Kind { get; } = Syncs.Count == 0 ? null : Syncs.Min(s => s.Kind);
    }
}
