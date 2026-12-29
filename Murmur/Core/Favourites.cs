namespace Murmur.Core;

// People whose messages flash in any chat. Counts for all of someone's characters.
public sealed class Favourites(List<string> all, Alts alts)
{
    public IReadOnlyList<string> All => all;

    public bool Has(string name, string world) =>
        all.Count > 0 && alts.Everyone(name, world).Any(w => all.Contains(Alts.Key(w.Name, w.World)));

    public void Set(string name, string world, bool on)
    {
        foreach (var (n, w) in alts.Everyone(name, world))
            all.Remove(Alts.Key(n, w));
        if (on)
            all.Add(Alts.Key(name, world));
    }

    public void Rename(string was, string now)
    {
        if (all.Remove(was) && !all.Contains(now))
            all.Add(now);
    }
}
