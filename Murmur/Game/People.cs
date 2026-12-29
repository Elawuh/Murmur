using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.UI.Info;
using Lumina.Excel.Sheets;

namespace Murmur.Game;

public sealed unsafe class People
{
    public static readonly (string Plugin, string Name, string Call)[] SyncPlugins =
    [
        ("LightlessSync", "Lightless", "LightlessSync.GetHandledAddresses"),
        ("MareSempiterne", "PlayerSync", "PlayerSync.GetHandledAddresses"),
    ];

    public static bool SyncOn => SyncPlugins.Any(s => OtherPlugins.IsOn(s.Plugin));

    private HashSet<(string Name, string World)> friends = [];
    private readonly Dictionary<(string Name, string World), string> pairs = [];
    private bool warned;
    private DateTime? shrunk;
    public TimeSpan Settle = TimeSpan.FromSeconds(8);

    public Func<IEnumerable<(string Name, string World)>> ReadFriends = GameFriends;
    public Func<IEnumerable<(nint Address, string Name, string World)>> ReadNearby = GameNearby;
    public Func<string, string, List<nint>?> AskSync = Ask;

    public IReadOnlyList<string> Syncs { get; private set; } = [];

    public bool HasSync => Syncs.Count > 0;

    public IEnumerable<string> Friends => friends.Select(f => f.Name);

    public IReadOnlyCollection<(string Name, string World)> FriendList => friends;

    public bool IsFriend(string name, string world) => friends.Contains((name, world));

    // Only good for this frame.
    public nint AddressOf(string name, string world) =>
        ReadNearby().Where(p => p.Name == name && p.World == world).Select(p => p.Address).FirstOrDefault();

    public string SyncedBy(string name, string world) => pairs.GetValueOrDefault((name, world), "");

    public bool Refresh()
    {
        try
        {
            var changed = false;
            var now = ReadFriends().ToHashSet();
            // While the game fetches the list again it is empty, and then grows. Wait until it stays like that.
            if (friends.IsProperSupersetOf(now) && shrunk is null)
                shrunk = DateTime.Now;
            else if (!friends.IsProperSupersetOf(now))
                shrunk = null;
            if (!now.SetEquals(friends) && !(DateTime.Now - shrunk < Settle))
            {
                (friends, shrunk) = (now, null);
                changed = true;
            }

            var lists = SyncPlugins.Select(p => (p.Name, List: AskSync(p.Plugin, p.Call))).Where(p => p.List is not null).ToList();
            Syncs = lists.ConvertAll(l => l.Name);
            if (lists.Count == 0)
            {
                changed |= pairs.Count > 0;
                pairs.Clear();
                return changed;
            }

            foreach (var (address, name, world) in ReadNearby())
            {
                var by = string.Join(" and ", lists.Where(l => l.List!.Contains(address)).Select(l => l.Name));
                if (by == SyncedBy(name, world))
                    continue;
                if (by.Length > 0)
                    pairs[(name, world)] = by;
                else
                    pairs.Remove((name, world));
                changed = true;
            }

            return changed;
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not look up friends or sync pairs. Further failures are not logged.");
            warned = true;
            return false;
        }
    }

    public void Clear()
    {
        friends = [];
        pairs.Clear();
    }

    private static List<(string, string)> GameFriends()
    {
        var found = new List<(string, string)>();
        var list = InfoProxyFriendList.Instance();
        if (list == null)
            return found;
        var worlds = Svc.Data.GetExcelSheet<World>();
        foreach (ref readonly var f in list->CharDataSpan)
            if (f.NameString is { Length: > 0 } name && worlds.GetRowOrDefault(f.HomeWorld) is { } w)
                found.Add((name, w.Name.ExtractText()));
        return found;
    }

    private static IEnumerable<(nint, string, string)> GameNearby() =>
        Svc
            .Objects.OfType<IPlayerCharacter>()
            .Select(p => (p.Address, p.Name.TextValue, p.HomeWorld.ValueNullable?.Name.ExtractText() ?? ""))
            .ToList();

    private static List<nint>? Ask(string plugin, string call)
    {
        if (!OtherPlugins.IsOn(plugin))
            return null;
        try
        {
            return Svc.Interface.GetIpcSubscriber<List<nint>>(call).InvokeFunc();
        }
        catch (Dalamud.Plugin.Ipc.Exceptions.IpcError)
        {
            return null;
        }
    }
}
