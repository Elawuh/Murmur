namespace Murmur.Core;

// The tells a character has popped out, and the windows they are in. Every other popout is shared.
[Serializable]
public sealed class OwnTells
{
    public List<string> Tells = [];
    public List<Dock> Docks = [];

    public static OwnTells Of(IEnumerable<string> popouts, IEnumerable<Dock> docks) =>
        new()
        {
            Tells = popouts.Where(Convs.IsTell).ToList(),
            Docks = docks.Where(d => d.Tabs().Any(Convs.IsTell)).Select(d => d.Copy()).ToList(),
        };

    // Swaps whatever another character left behind for these. Docks.Sync has to tidy up afterwards.
    public void Use(List<string> popouts, List<Dock> docks, Func<string, string> now)
    {
        var tells = Tells.Select(now).Distinct().ToList();
        popouts.RemoveAll(p => Convs.IsTell(p) && !tells.Contains(p));
        var missing = tells.Except(popouts).ToHashSet();
        popouts.AddRange(missing);
        foreach (var d in Docks.Select(d => d.Copy()))
        {
            foreach (var l in d.Root.Leaves())
                (l.Tabs, l.Open) = (l.Tabs.Select(now).ToList(), now(l.Open));
            if (!d.Tabs().Any(missing.Contains))
                continue;
            var at = docks.FindIndex(o => o.Id == d.Id);
            if (at < 0)
                docks.Add(d);
            else
                docks[at].Root = d.Root;
        }
    }
}
