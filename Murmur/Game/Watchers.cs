using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;

namespace Murmur.Game;

public sealed class Watchers(Func<bool> enabled, Func<bool> party)
{
    private const int Keep = 200;

    private static readonly TimeSpan SameLook = TimeSpan.FromSeconds(10),
        Quiet = TimeSpan.FromSeconds(60);
    private readonly List<Watcher> all = [];
    private DateTime next;
    private bool warned;
    private readonly Dictionary<(string, string), DateTime> lastLook = [];
    public Func<bool, IEnumerable<(string Name, string World)>> Read = Around;
    public Func<DateTime> Clock = () => DateTime.Now;

    public event Action<string, string>? Noticed;

    public IReadOnlyList<Watcher> All => all;

    public int Count { get; private set; }

    public bool IsLooking(string name, string world)
    {
        for (var i = 0; i < all.Count && all[i].Now; i++)
            if (all[i].Name == name && all[i].World == world)
                return true;
        return false;
    }

    public void Update()
    {
        var now = Clock();
        if (now < next)
            return;
        next = now.AddSeconds(0.15);
        List<(string Name, string World)> looking;
        try
        {
            looking = enabled() ? Read(party()).Distinct().ToList() : [];
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not see who is targeting you. Further failures are not logged.");
            warned = true;
            looking = [];
        }

        if (looking.Count == 0 && Count == 0)
            return;
        foreach (var w in all.Where(w => w.Now && !looking.Contains((w.Name, w.World))))
            w.Now = false;
        foreach (var (name, world) in looking)
        {
            var w = all.Find(w => w.Name == name && w.World == world);
            if (w is null || (!w.Now && now - w.Last > SameLook))
                all.Add(
                    w = new Watcher
                    {
                        Name = name,
                        World = world,
                        Since = now,
                    }
                );
            w.Now = true;
            w.Last = now;
            if (!lastLook.TryGetValue((name, world), out var last) || now - last > Quiet)
                Noticed?.Invoke(name, world);
            lastLook[(name, world)] = now;
        }

        Count = looking.Count;
        var sorted = all.OrderByDescending(w => w.Now).ThenByDescending(w => w.Now ? w.Since : w.Last).ToList();
        all.Clear();
        all.AddRange(sorted.Where((w, i) => w.Now || i < Count + Keep));
    }

    public void Clear() => all.RemoveAll(w => !w.Now);

    public void Reset()
    {
        all.Clear();
        lastLook.Clear();
        Count = 0;
    }

    private static IEnumerable<(string, string)> Around(bool withParty)
    {
        if (Svc.ClientState.IsPvP || Svc.Objects.LocalPlayer is not { } me)
            return [];
        var id = me.GameObjectId;
        return Svc
            .Objects.OfType<IPlayerCharacter>()
            .Where(p => p.TargetObjectId == id && p.GameObjectId != id && (withParty || !p.StatusFlags.HasFlag(StatusFlags.PartyMember)))
            .Select(p => (p.Name.TextValue, p.HomeWorld.ValueNullable?.Name.ExtractText() ?? ""))
            .ToList();
    }

    public sealed class Watcher
    {
        public required string Name,
            World;
        public DateTime Since,
            Last;
        public bool Now;
    }
}
