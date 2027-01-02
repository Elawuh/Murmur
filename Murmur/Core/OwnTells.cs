namespace Murmur.Core;

// The tells and linkshells a character has popped out, and the windows they are in. Every other popout is shared.
[Serializable]
public sealed class OwnTells
{
    public List<string> Tells = [];
    public List<Dock> Docks = [];

    // Which linkshell each number was. Without this it is from when only tells were kept apart.
    public Dictionary<string, string>? Shells;

    // Every tell with a tab, and when it was last written in. They come back at login, however much was said since.
    public Dictionary<string, DateTime>? Open;

    public static OwnTells Of(IEnumerable<string> popouts, IEnumerable<Dock> docks, Dictionary<string, string>? shells)
    {
        var own = new OwnTells { Shells = shells };
        own.Tells = popouts.Where(own.Has).ToList();
        own.Docks = docks.Where(d => d.Tabs().Any(own.Has)).Select(d => d.Copy()).ToList();
        return own;
    }

    private bool Has(string conv) => Convs.IsTell(conv) || (Shells is not null && Convs.IsLinkshell(conv));

    // Swaps whatever another character left behind for these. Docks.Sync has to tidy up afterwards.
    public void Use(List<string> popouts, List<Dock> docks, Func<string, string> now)
    {
        var tells = Tells.Select(now).Distinct().ToList();
        popouts.RemoveAll(p => Has(p) && !tells.Contains(p));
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
