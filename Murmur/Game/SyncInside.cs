using System.Collections;
using System.Diagnostics;
using FFXIVClientStructs.FFXIV.Client.Sound;
using Murmur.Core;

namespace Murmur.Game;

// Lightless and PlayerSync only tell other plugins who is paired. The rest is read from inside them, so an update of theirs
// can break it: whatever is missing is left out. Nothing of theirs is kept, or they could not be unloaded.
public sealed unsafe partial class SyncInside
{
    public const string Lightless = "Lightless",
        PlayerSync = "PlayerSync";
    private const string LightFinder = "LightlessSync.Services.LightFinder.";
    private static readonly TimeSpan ListsLast = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ForLists = TimeSpan.FromMilliseconds(0.5);
    private const int AtLeast = 8;

    private readonly HashSet<string> warned = [];
    private readonly SoundLog sounds = new();
    private readonly Dictionary<string, (DateTime At, string[] Paths)> animations = [];
    private bool told;
    private TimeSpan spent;
    private string turn = "";

    public bool Effects = true;

    // Notes and the names of syncshells, which only the open list shows.
    public bool Notes = true;

    // How long each plugin took to answer.
    public string Took { get; private set; } = "";

    public List<SyncPair> Read(Func<string, string, bool> remembered)
    {
        var all = new List<SyncPair>();
        (Took, spent) = ("", TimeSpan.Zero);
        var now = DateTime.UtcNow;
        foreach (var (key, list) in animations)
            if (now - list.At > ListsLast * 5)
                animations.Remove(key);
        turn = animations.Count > 0 ? animations.MinBy(a => a.Value.At).Key : "";
        foreach (var (id, name, _) in People.SyncPlugins)
        {
            var from = Stopwatch.GetTimestamp();
            Try(name, "read its pairs", () =>
            {
                if (Find(id) is { } found)
                    all.AddRange(
                        name == Lightless
                            ? ReadLightless(found, uid => remembered(name, uid))
                            : ReadPlayerSync(found, uid => remembered(name, uid))
                    );
            });
            Took += $"{name} {Stopwatch.GetElapsedTime(from).TotalMilliseconds:0.0} ";
        }

        if (all.Count > 0 && Notes && !told)
        {
            told = true;
            Svc.Log.Info(
                "Sync pairs read: {Pairs}, with a size: {Sized}, sounds: {Sounds}, notes: {Notes}",
                all.Count,
                all.Count(p => p.Cost is not null),
                all.Count(p => p.Sound is not null),
                all.Count(p => p.Note.Length > 0)
            );
        }
        return all;
    }

    private List<SyncPair> ReadLightless(Found f, Func<string, bool> remembered)
    {
        var manager = f.Service("LightlessSync.PlayerData.Pairs.PairManager");
        var all = new List<SyncPair>();
        foreach (var pair in Items(Call(manager, "EnumeratePairs")))
        {
            // Most are not around, and whether they are paused takes the plugin longer to say.
            var visible = Get(pair, "IsVisible") is true;
            var uid = Uid(pair);
            if (!visible && !remembered(uid))
                continue;
            var paused = Get(pair, "IsPaused") is true;
            if (!visible && !paused)
                continue;
            var ids = Items(Get(pair, "UserPair.Groups")).Select(g => g.ToString()!).ToList();
            var shells = !Notes
                ? ids
                : ids.Select(gid => ShellName(f, Lightless, OutOf(manager, "TryGetGroupByGid", gid)) is { Length: > 0 } s ? s : gid)
                    .ToList();
            var state = paused ? null : Call(pair, "GetDisplayRuntimeState", true, true);
            var sound = state is null ? null : Get(state, "RecentSoundActivity");
            all.Add(
                new SyncPair(Lightless, uid, SyncPair.KindOf(Get(pair, "IsDirectlyPaired") is true, shells.ConvertAll(_ => false)), shells)
                {
                    ShellIds = ids,
                    Alias = Get(pair, "UserData.Alias") as string ?? "",
                    Note = Note(f, Lightless, "GetNoteForUid", uid),
                    Address = Get(pair, "PlayerCharacter") as nint? ?? 0,
                    Off = Off(pair),
                    Animations = Animations("l" + uid, pair, () =>
                        Items((Get(pair, "LastAppliedModPaths") as IReadOnlyDictionary<string, string>)?.Keys)
                    ),
                    Paused = paused,
                    HasProfile = true,
                    Cost = Cost(
                        Number(state, "LastAppliedApproximateEffectiveVramBytes") is >= 0 and var made
                            ? made
                            : Number(state, "LastAppliedApproximateVramBytes"),
                        Number(state, "Triangles.Active"),
                        Number(state, "LastAppliedDataBytes")
                    ),
                    Sound = sounds.Note(
                        "l" + uid,
                        Get(sound, "LastObservedAtUtc") as DateTime?,
                        Get(sound, "IsCurrentlyPlaying") is true,
                        DateTime.UtcNow
                    ),
                }
            );
        }

        return all;
    }

    private List<SyncPair> ReadPlayerSync(Found f, Func<string, bool> remembered)
    {
        var manager = f.Service("MareSynchronos.PlayerData.Pairs.PairManager");
        var shellsOf = Get(manager, "PairsWithGroups") as IDictionary;
        HashSet<string>? audible = null;
        var all = new List<SyncPair>();
        foreach (var pair in Items(shellsOf?.Keys))
        {
            // Most are not around, and whether they are paused takes the plugin longer to say.
            var visible = Get(pair, "IsVisible") is true;
            var uid = Uid(pair);
            if (!visible && !remembered(uid))
                continue;
            var paused = Get(pair, "IsPaused") is true;
            if (!visible && !paused)
                continue;
            var shells = Items(shellsOf![pair]).ToList();
            var (key, now) = ("p" + uid, DateTime.UtcNow);
            var loaded = (Get(pair, "LastLoadedSoundSinceRedrawTime") as DateTimeOffset?)?.UtcDateTime;
            var playing =
                loaded is { } at
                && Get(pair, "LastLoadedSoundSinceRedraw") is string file
                && sounds.StillPlaying(key, at, (audible ??= Audible()).Contains(Clean(file)), now);
            all.Add(
                new SyncPair(
                    PlayerSync,
                    uid,
                    SyncPair.KindOf(Get(pair, "IsDirectlyPaired") is true, shells.ConvertAll(IsZone)),
                    Notes ? shells.Where(s => !IsZone(s)).Select(s => ShellName(f, PlayerSync, s)).Where(s => s.Length > 0).ToList() : []
                )
                {
                    ShellIds = shells.Where(s => !IsZone(s)).Select(s => Get(s, "Group.GID")).OfType<string>().ToList(),
                    Alias = Get(pair, "UserData.Alias") as string ?? "",
                    Note = Note(f, PlayerSync, "GetNoteForUid", uid),
                    Address = Get(pair, "Address") as nint? ?? 0,
                    Off = Off(pair),
                    Animations = Animations(key, pair, () =>
                        Items((Get(Field(Get(pair, "DataHandler"), "_cachedData"), "FileReplacements") as IDictionary)?.Values)
                            .SelectMany(Items)
                            .SelectMany(f => Items(Get(f, "GamePaths")))
                    ),
                    Paused = paused,
                    HasProfile = !paused && Get(pair, "HasProfile") is true,
                    Cost = paused
                        ? null
                        : Cost(
                            Number(pair, "LastAppliedApproximateVRAMBytes"),
                            Number(pair, "LastAppliedDataTris"),
                            Number(pair, "LastAppliedDataBytes")
                        ),
                    Sound = sounds.Note(key, loaded, playing, now),
                }
            );
        }

        return all;
    }

    // Everyone you paused, wherever they are. Only their ID and your note are known. False when there was no time for all.
    public bool ReadPaused(string plugin, List<SyncPair> all, HashSet<string> seen, TimeSpan time)
    {
        var (done, from, n) = (true, Stopwatch.GetTimestamp(), 0);
        Try(plugin, "read who is paused", () =>
        {
            if (Running(plugin) is not { } f)
                return;
            var manager = f.Service(Root(plugin) + ".PlayerData.Pairs.PairManager");
            var shellsOf = plugin == Lightless ? null : Get(manager, "PairsWithGroups") as IDictionary;
            foreach (var pair in Items(plugin == Lightless ? Call(manager, "EnumeratePairs") : shellsOf?.Keys))
            {
                var uid = Uid(pair);
                if (seen.Contains(uid))
                    continue;
                if (n++ >= AtLeast && Stopwatch.GetElapsedTime(from) > time)
                {
                    done = false;
                    return;
                }
                seen.Add(uid);
                if (Get(pair, "UserPair.OwnPermissions") is not { } own || (Convert.ToInt32(own) & ValueOf(own.GetType(), "Paused")) == 0)
                    continue;
                var direct = Get(pair, "IsDirectlyPaired") is true;
                var shells = shellsOf is null
                    ? Items(Get(pair, "UserPair.Groups")).Select(g => (Id: g.ToString()!, Zone: false)).ToList()
                    : Items(shellsOf[pair]).Select(s => (Id: Get(s, "Group.GID") as string ?? "", Zone: IsZone(s))).ToList();
                all.Add(
                    new SyncPair(plugin, uid, SyncPair.KindOf(direct, shells.ConvertAll(s => s.Zone)), [])
                    {
                        ShellIds = shells.Where(s => !s.Zone).Select(s => s.Id).ToList(),
                        Alias = Get(pair, "UserData.Alias") as string ?? "",
                        Note = Note(f, plugin, "GetNoteForUid", uid),
                        Paused = true,
                    }
                );
            }
        });
        return done;
    }

    private static ModCost? Cost(long memory, long triangles, long files) =>
        memory < 0 && triangles < 0 ? null : ModCost.FromSync(Math.Max(0, memory), Math.Max(0, triangles), Math.Max(0, files));

    public string State(string plugin)
    {
        var state = "";
        Try(plugin, "read its connection", () =>
        {
            if (Running(plugin) is { } f)
                state = Get(f.Service(Root(plugin) + ".WebAPI.ApiController"), "ServerState")?.ToString() ?? "";
        });
        return state;
    }

    // Your own ID there, which can be another one on every character.
    public string Self(string plugin)
    {
        var self = "";
        Try(plugin, "read your ID", () =>
        {
            if (Running(plugin) is { } f)
                self = Get(f.Service(Root(plugin) + ".WebAPI.ApiController"), "UID") as string ?? "";
        });
        return self;
    }

    public Broadcasts ReadBroadcasts()
    {
        var (finders, shells) = (new List<Finder>(), new List<OpenShell>());
        Try(Lightless, "read Lightfinder", () =>
        {
            if (Running(Lightless) is not { } f)
                return;
            foreach (var p in FinderPlayers(f))
                if (Get(p, "Name") is string { Length: > 0 } name)
                    finders.Add(new Finder(name, Get(p, "World") as string ?? ""));
            foreach (var s in Items(Call(f.Service(LightFinder + "LightFinderSyncshellService"), "GetNearbySyncshells")))
                if (Get(s, "IsOwnBroadcast") is not true && ShellName(f, Lightless, Get(s, "Shell")) is { Length: > 0 } shell)
                    shells.Add(
                        new OpenShell(Lightless, shell, Get(s, "BroadcasterName") as string ?? "", 0, Get(s, "AlreadyJoined") is true)
                    );
        });
        Try(PlayerSync, "read nearby syncshells", () =>
        {
            if (Running(PlayerSync) is not { } f)
                return;
            var manager = f.Service("MareSynchronos.PlayerData.Pairs.IBroadcastManager");
            var mine = (Get(f.Service("MareSynchronos.PlayerData.Pairs.PairManager"), "Groups") as IDictionary)?.Keys;
            var joined = Items(mine).Select(g => Get(g, "GID") as string).ToHashSet();
            var own = Get(manager, "BroadcastingGroupId") as string;
            foreach (var s in Items(Get(manager, "AvailableBroadcastGroups")))
                if (Get(s, "Group.GID") is string id && id != own && ShellName(f, PlayerSync, s) is { Length: > 0 } shell)
                    shells.Add(new OpenShell(PlayerSync, shell, "", (int)Math.Clamp(Members(s), 0, 99999), joined.Contains(id)));
        });
        return new Broadcasts(finders, shells);
    }

    private static ulong Members(object shell) => Get(shell, "CurrentMemberCount") as ulong? ?? 0;

    private static IEnumerable<object> FinderPlayers(Found f) =>
        Items(Call(f.Service(LightFinder + "LightFinderPlayerService"), "GetNearbyPlayers"));

    // The lists are long, so they are not gone through every time, and only for a moment. The oldest one always gets its turn.
    private string[] Animations(string key, object pair, Func<IEnumerable<object>> paths)
    {
        if (!Effects || Get(pair, "IsPaused") is true || Off(pair).HasFlag(PairParts.Animations))
            return [];
        var now = DateTime.UtcNow;
        var had = animations.TryGetValue(key, out var known);
        if ((had && now - known.At < ListsLast) || (spent > ForLists && key != turn))
            return known.Paths ?? [];
        var from = Stopwatch.GetTimestamp();
        var found = paths().OfType<string>().Where(p => p.EndsWith(".pap", StringComparison.OrdinalIgnoreCase)).ToArray();
        animations[key] = (now, found);
        spent += Stopwatch.GetElapsedTime(from);
        return found;
    }

    private static PairParts Off(object pair)
    {
        var off = PairParts.None;
        if (Get(pair, "UserPair.OwnPermissions") is not { } own)
            return off;
        var set = Convert.ToInt32(own);
        foreach (var p in SyncPair.Parts)
            if ((set & Flag(own, p)) != 0)
                off |= p;
        return off;
    }

    private static int Flag(object own, PairParts part) =>
        ValueOf(own.GetType(), "Disable" + (part == PairParts.Vfx ? "VFX" : part.ToString()));

    private static string Uid(object pair) => Get(pair, "UserData.UID") as string ?? "";

    private static bool IsZone(object shell) => Get(shell, "PublicData.IsZoneSync") is true;

    public List<SyncShell> ReadShells(IReadOnlyCollection<(string Plugin, string Id)> which)
    {
        var all = new List<SyncShell>();
        foreach (var ids in which.GroupBy(w => w.Plugin, w => w.Id))
            Try(ids.Key, "read its syncshells", () =>
            {
                if (Running(ids.Key) is not { } f)
                    return;
                foreach (var id in ids)
                    if (ShellOf(f, ids.Key, id) is { } shell)
                        all.Add(Shell(f, ids.Key, id, shell));
            });
        return all;
    }

    // Every one you are in, also with nobody around. Only for when you ask, as it can be a lot.
    public List<SyncShell> AllShells(string plugin)
    {
        var all = new List<SyncShell>();
        Try(plugin, "read your syncshells", () =>
        {
            if (Running(plugin) is not { } f)
                return;
            foreach (var shell in ShellsIn(f, plugin))
                if (!IsZone(shell) && Get(shell, "Group.GID") is string id)
                    all.Add(Shell(f, plugin, id, shell));
        });
        return all;
    }

    private SyncShell Shell(Found f, string plugin, string id, object shell) =>
        new(plugin, id, ShellName(f, plugin, shell), (Convert.ToInt32(Get(shell, "GroupUserPermissions")) & PausedFlag(shell)) != 0);

    private static IEnumerable<object> ShellsIn(Found f, string plugin)
    {
        var manager = f.Service(Root(plugin) + ".PlayerData.Pairs.PairManager");
        return plugin == Lightless
            ? Items(Get(Call(manager, "GetCollectionView"), "Groups"))
            : Items((Get(manager, "Groups") as IDictionary)?.Values);
    }

    private static object? ShellOf(Found f, string plugin, string id)
    {
        return plugin == Lightless
            ? OutOf(f.Service(Root(plugin) + ".PlayerData.Pairs.PairManager"), "TryGetGroupByGid", id)
            : ShellsIn(f, plugin).FirstOrDefault(s => Get(s, "Group.GID") as string == id);
    }

    private static int PausedFlag(object shell) => ValueOf(Get(shell, "GroupUserPermissions")!.GetType(), "Paused");

    // As the plugins do it: your own note first, then its name, then its code.
    private string ShellName(Found f, string plugin, object? shell) =>
        Get(shell, "Group.GID") is string id && Note(f, plugin, "GetNoteForGid", id) is { Length: > 0 } note
            ? note
            : Get(shell, "Group.AliasOrGID") as string ?? "";

    private string Note(Found f, string plugin, string method, string id)
    {
        var note = "";
        if (!Notes)
            return note;
        Try(plugin, "read your notes", () =>
            note = Call(f.Service(Root(plugin) + ".Services.ServerConfiguration.ServerConfigurationManager"), method, id) as string ?? ""
        );
        return note.Trim();
    }

    private static string Clean(string path) => path.Replace('\\', '/').ToLowerInvariant();

    private static HashSet<string> Audible()
    {
        var files = new HashSet<string>();
        var manager = SoundManager.Instance();
        if (manager == null)
            return files;
        var sound = (ISoundData*)manager->ActiveSoundDataListHead;
        for (var i = 0; sound != null && i < 512; i++)
        {
            var file = sound->GetSoundResourceHandle();
            if (file != null && sound->IsPlaying())
                files.Add(Clean(file->FileName.ToString()));
            sound = sound->Next;
        }

        return files;
    }

    public void Clear()
    {
        sounds.Clear();
        animations.Clear();
    }

    private bool Try(string plugin, string what, Action act)
    {
        try
        {
            act();
            return true;
        }
        catch (Exception e)
        {
            if (warned.Add(plugin + what))
                Svc.Log.Warning(e, "Could not {What} in {Plugin}. Further failures are not logged.", what, plugin);
            return false;
        }
    }
}
