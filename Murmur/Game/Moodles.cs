using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Ipc.Exceptions;
using Murmur.Core;
using Info = (
    int Version,
    System.Guid Id,
    int Icon,
    string Title,
    string Text,
    string Effect,
    long Length,
    int Type,
    int Stacks,
    int StackSteps,
    uint Modifiers,
    System.Guid Chained,
    int ChainOn,
    string Applier,
    string Dispeller,
    bool Permanent
);

namespace Murmur.Game;

public sealed class Moodles
{
    private const int AtOnce = 20;
    private static readonly TimeSpan Between = TimeSpan.FromSeconds(0.5),
        Old = TimeSpan.FromSeconds(2),
        Linger = TimeSpan.FromSeconds(1);

    private readonly Dictionary<(string Name, string World), (DateTime At, IReadOnlyList<Moodle> List)> known = [];
    private readonly Dictionary<(string Name, string World), DateTime> wants = [];
    private DateTime next;
    private bool warned;

    public Func<bool> Running = () => Svc.Interface.InstalledPlugins.Any(p => p.InternalName == "Moodles" && p.IsLoaded);
    public Func<IEnumerable<(nint Address, string Name, string World)>> ReadNearby = GameNearby;
    public Func<nint, List<Info>?> Ask = address =>
        Svc.Interface.GetIpcSubscriber<nint, List<Info>>("Moodles.GetStatusManagerInfoByPtrV2").InvokeFunc(address);
    public Func<DateTime> Clock = () => DateTime.Now;

    public IReadOnlyList<Moodle> Of(string name, string world) => known.TryGetValue((name, world), out var k) ? k.List : [];

    public IReadOnlyList<Moodle> Want(string name, string world)
    {
        if (wants.TryAdd((name, world), default) && !known.ContainsKey((name, world)))
            next = default;
        wants[(name, world)] = Clock() + Linger;
        return Of(name, world);
    }

    public void Update(bool all)
    {
        var now = Clock();
        if (wants.Count > 0)
            foreach (var (who, until) in wants.ToList())
                if (until < now)
                    wants.Remove(who);
        if (!all && wants.Count == 0)
        {
            Clear();
            return;
        }
        if (now < next)
            return;
        next = now + Between;
        try
        {
            if (!Running())
            {
                known.Clear();
                return;
            }
            // The addresses are only good for this frame, so they are read and used right here.
            var near = ReadNearby().Where(p => all || wants.ContainsKey((p.Name, p.World))).DistinctBy(p => (p.Name, p.World)).ToList();
            var here = near.Select(p => (p.Name, p.World)).ToHashSet();
            foreach (var gone in known.Keys.Where(k => !here.Contains(k)).ToList())
                known.Remove(gone);
            foreach (
                var p in near.Select(p =>
                        (p.Address, Key: (p.Name, p.World), At: known.TryGetValue((p.Name, p.World), out var k) ? k.At : default)
                    )
                    .Where(p => now - p.At >= Old)
                    .OrderBy(p => p.At)
                    .Take(AtOnce)
            )
                known[p.Key] = (now, Moodle.Read(Ask(p.Address)));
        }
        catch (Exception e)
        {
            known.Clear();
            // Not ready is normal while Moodles is starting.
            if (e is IpcNotReadyError)
                return;
            if (!warned)
                Svc.Log.Warning(e, "Could not ask Moodles. Further failures are not logged.");
            warned = true;
        }
    }

    public void Clear()
    {
        if (known.Count > 0)
            known.Clear();
        next = default;
    }

    private static IEnumerable<(nint, string, string)> GameNearby()
    {
        if (Svc.ClientState.IsPvP || Svc.Objects.LocalPlayer is not { } me)
            return [];
        return Svc
            .Objects.OfType<IPlayerCharacter>()
            .Where(p => p.GameObjectId != me.GameObjectId && p.Name.TextValue.Length > 0)
            .Select(p => (p.Address, p.Name.TextValue, p.HomeWorld.ValueNullable?.Name.ExtractText() ?? ""))
            .ToList();
    }
}
