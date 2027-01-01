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
    private HashSet<(string Name, string World)> company = [];
    private readonly HashSet<(string Name, string World)> spoke = [];
    private Dictionary<(string Name, string World), ulong> states = [];
    private DateTime nextCompany,
        nextStates;
    private bool warned;
    private DateTime? shrunk;
    public TimeSpan Settle = TimeSpan.FromSeconds(8);

    public Func<IEnumerable<(string Name, string World)>> ReadFriends = GameFriends;
    public Func<IEnumerable<(nint Address, string Name, string World)>> ReadNearby = GameNearby;
    public Func<IEnumerable<(string Name, string World)>> ReadCompany = GameCompany;
    public Func<IEnumerable<(string Name, string World, ulong States)>> ReadStates = GameStates;
    public Func<string, string, string> ReadTag = GameTag;
    public Func<string, string, List<nint>?> AskSync = Ask;

    public IReadOnlyList<string> Syncs { get; private set; } = [];

    public bool HasSync => Syncs.Count > 0;

    // Whether anything shows them.
    public bool ReadsSync { get; set; } = true;

    private List<uint>? shown;
    private ulong wanted;

    public IEnumerable<string> Friends => friends.Select(f => f.Name);

    public IReadOnlyCollection<(string Name, string World)> FriendList => friends;

    public IReadOnlyCollection<(string Name, string World)> CompanyList => company;

    public bool IsFriend(string name, string world) => friends.Contains((name, world));

    // In the player's own free company, as far as the game has said so.
    public bool IsCompany(string name, string world) => company.Contains((name, world)) || spoke.Contains((name, world));

    public bool IsCompany(string name) => company.Any(c => c.Name == name) || spoke.Any(c => c.Name == name);

    // What someone near is doing, of what is shown on names.
    public ulong StatesOf(string name, string world) => states.GetValueOrDefault((name, world));

    // The same for someone that is pointed at, whatever is shown on names.
    public ulong DoingNow(string name, string world)
    {
        if (DateTime.UtcNow - now.At > TimeSpan.FromSeconds(1))
            now = (ReadStates().GroupBy(p => (p.Name, p.World)).ToDictionary(g => g.Key, g => g.First().States), DateTime.UtcNow);
        return now.All.GetValueOrDefault((name, world));
    }

    private (Dictionary<(string Name, string World), ulong> All, DateTime At) now = ([], default);

    public void Show(List<uint> statuses)
    {
        if (ReferenceEquals(shown, statuses))
            return;
        (shown, wanted, nextStates) = (statuses, Statuses.Bits(statuses), default);
    }

    // Said something in the chat of the free company just now.
    public void Heard(string name, string world) => spoke.Add((name, world));

    // Only of someone who is near.
    public string TagOf(string name, string world) => ReadTag(name, world);

    // Only good for this frame.
    public nint AddressOf(string name, string world) =>
        ReadNearby().Where(p => p.Name == name && p.World == world).Select(p => p.Address).FirstOrDefault();

    public string SyncedBy(string name, string world) => pairs.GetValueOrDefault((name, world), "");

    // Whether anything changed about anyone this is asked of. Without it, about anyone.
    public bool Refresh(Func<string, string, bool>? matters = null)
    {
        matters ??= (_, _) => true;
        try
        {
            var changed = false;
            var now = ReadFriends().ToHashSet();
            // While the game fetches the list again it is empty, and then grows. Wait until it stays like that.
            if (friends.IsProperSupersetOf(now) && shrunk is null)
                shrunk = DateTime.UtcNow;
            else if (!friends.IsProperSupersetOf(now))
                shrunk = null;
            if (!now.SetEquals(friends) && !(DateTime.UtcNow - shrunk < Settle))
            {
                (friends, shrunk) = (now, null);
                changed = true;
            }

            if (DateTime.UtcNow >= nextCompany)
            {
                nextCompany = DateTime.UtcNow.AddSeconds(5);
                var members = ReadCompany().ToHashSet();
                // The game drops its list now and then. Nobody left because of that.
                // And what it has can be only who is online.
                var more = members.Except(company).ToList();
                if (more.Count > 0)
                {
                    changed |= more.Exists(m => matters(m.Name, m.World));
                    company = [.. company, .. more];
                }
            }

            // Chats are laid out again after a change, so those of a few seconds go together.
            if (DateTime.UtcNow >= nextStates)
            {
                nextStates = DateTime.UtcNow.AddSeconds(3);
                var doing = new Dictionary<(string Name, string World), ulong>();
                if (wanted != 0)
                    foreach (var p in ReadStates())
                        if ((p.States & wanted) is > 0 and var some)
                            doing[(p.Name, p.World)] = some;
                changed |= doing.Except(states).Concat(states.Except(doing)).Any(p => matters(p.Key.Name, p.Key.World));
                states = doing;
            }

            var lists = SyncPlugins
                .Where(_ => ReadsSync)
                .Select(p => (p.Name, List: AskSync(p.Plugin, p.Call)))
                .Where(p => p.List is not null)
                .ToList();
            Syncs = lists.ConvertAll(l => l.Name);
            if (lists.Count == 0)
            {
                changed |= pairs.Keys.Any(p => matters(p.Name, p.World));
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
                changed |= matters(name, world);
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
        (friends, company, states, nextCompany, nextStates) = ([], [], [], default, default);
        spoke.Clear();
        pairs.Clear();
    }

    private static List<(string, string)> GameFriends()
    {
        var list = InfoProxyFriendList.Instance();
        return list == null ? [] : Listed(list->CharDataSpan);
    }

    private static List<(string, string)> GameCompany()
    {
        var list = InfoProxyFreeCompanyMember.Instance();
        return list == null ? [] : Listed(list->CharDataSpan);
    }

    private static List<(string, string)> Listed(ReadOnlySpan<InfoProxyCommonList.CharacterData> all)
    {
        var found = new List<(string, string)>();
        var worlds = Svc.Data.GetExcelSheet<World>();
        foreach (ref readonly var f in all)
            if (f.NameString is { Length: > 0 } name && worlds.GetRowOrDefault(f.HomeWorld) is { } w)
                found.Add((name, w.Name.ExtractText()));
        return found;
    }

    private static string GameTag(string name, string world) => GameActions.Nearby(name, world)?.CompanyTag.TextValue ?? "";

    private static IEnumerable<(nint, string, string)> GameNearby() =>
        Players.Here.Select(p => (p.Address, p.Name.TextValue, p.HomeWorld.ValueNullable?.Name.ExtractText() ?? "")).ToList();

    // Friends are also known to be a mentor or so when they're far away.
    private static List<(string, string, ulong)> GameStates()
    {
        if (Svc.ClientState.IsPvP)
            return [];
        var friends = GameActions.LastingOfFriends();
        var all = new List<(string, string, ulong)>();
        foreach (var p in Players.Here)
        {
            friends.Remove((p.Name.TextValue, (ushort)p.HomeWorld.RowId), out var lasting);
            all.Add((p.Name.TextValue, p.HomeWorld.ValueNullable?.Name.ExtractText() ?? "", Statuses.Bit(p.OnlineStatus.RowId) | lasting));
        }

        var worlds = Svc.Data.GetExcelSheet<World>();
        all.AddRange(friends.Select(f => (f.Key.Name, worlds.GetRowOrDefault(f.Key.Home)?.Name.ExtractText() ?? "", f.Value)));
        return all;
    }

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
