using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Lumina.Excel.Sheets;
using Murmur.Core;

namespace Murmur.Game;

// Penumbra tells which file it loads for whom. The sync plugins listen to the same thing.
public sealed class ModWatch : IDisposable
{
    private readonly ModLog log = new();
    private readonly Dictionary<ushort, string> names = [];
    private bool listening,
        warned,
        failed;

    public Action<Action<nint, string, string>, bool> Listen = Penumbra;
    public Func<nint, List<ushort>> ReadMoves = Moves;
    public Func<ushort, string> NameOf = Name;
    public Func<IReadOnlyList<nint>, HashSet<nint>> ReadEffects = RunningEffects.Modded;

    public void Update(bool on)
    {
        if (on == listening)
            return;
        listening = on;
        try
        {
            Listen(log.Loaded, on);
        }
        catch (Exception e)
        {
            if (!warned)
                Svc.Log.Warning(e, "Could not listen to Penumbra. Modded animations and VFX are not shown.");
            warned = true;
        }
        if (!on)
            log.Clear();
    }

    public HashSet<nint> Glowing(IReadOnlyList<nint> people)
    {
        if (people.Count == 0 || failed)
            return [];
        try
        {
            return ReadEffects(people);
        }
        catch (Exception e)
        {
            failed = true;
            Svc.Log.Warning(e, "Could not read running effects. Only new ones are shown.");
            return [];
        }
    }

    public (Heard? Animation, Heard? Vfx) Of(nint address, string who, IReadOnlyCollection<string> listed, bool glowing, DateTime now) =>
        log.Of(address, who, () => ReadMoves(address).ConvertAll(Known), now, listed, glowing);

    public void Prune(DateTime now) => log.Prune(now);

    public void Dispose() => Update(false);

    private string Known(ushort id) => names.TryGetValue(id, out var name) ? name : names[id] = NameOf(id);

    private static void Penumbra(Action<nint, string, string> heard, bool on)
    {
        var call = Svc.Interface.GetIpcSubscriber<nint, string, string, object>("Penumbra.GameObjectResourcePathResolved");
        if (on)
            call.Subscribe(heard);
        else
            call.Unsubscribe(heard);
    }

    private static unsafe List<ushort> Moves(nint address)
    {
        var all = new List<ushort>();
        foreach (var id in ((Character*)address)->Timeline.TimelineSequencer.TimelineIds)
            if (id != 0)
                all.Add(id);
        return all;
    }

    private static string Name(ushort id) => Svc.Data.GetExcelSheet<ActionTimeline>().GetRowOrDefault(id)?.Key.ExtractText() ?? "";
}
