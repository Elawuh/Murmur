namespace Murmur.Core;

// Who used to be called what, as "Name@World" from old to now. An empty one is a name someone else has taken since.
public sealed class Renames(Dictionary<string, string> known)
{
    public string Now(string key) => known.GetValueOrDefault(key) is { Length: > 0 } now ? now : key;

    public string Conv(string conv) =>
        known.Count > 0 && Convs.IsTell(conv) && Convs.ReplyTarget(conv) is { } t
            ? Convs.Tell(Alts.Split(Now(Alts.Key(t.Name, t.World))))
            : conv;

    public IEnumerable<string> Before(string key) => known.Count == 0 ? [] : known.Where(k => k.Value == key).Select(k => k.Key);

    public IEnumerable<(string Was, string Now)> Names =>
        known.Where(k => k.Value.Length > 0).Select(k => (Alts.Split(k.Key).Name, Alts.Split(k.Value).Name)).Where(n => n.Item1 != n.Item2);

    public bool Follows(string key) => !known.ContainsKey(key);

    public void Add(string was, string now)
    {
        // Back to an old name.
        known.Remove(now);
        foreach (var k in known.Where(k => k.Value == was).Select(k => k.Key).ToList())
            known[k] = now;
        known[was] = now;
    }

    // Someone talks under a name that was given up.
    public bool Taken(string key)
    {
        if (known.GetValueOrDefault(key) is not { Length: > 0 })
            return false;
        known[key] = "";
        return true;
    }
}
