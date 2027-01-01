namespace Murmur.Core;

[Serializable]
public sealed class AltGroup
{
    public List<string> Who = [];
}

public sealed class Alts(List<AltGroup> all, Renames? renames = null)
{
    private Dictionary<string, string>? mains;

    public IReadOnlyList<AltGroup> All => all;

    public static string Key(string name, string world) => $"{name}@{world}";

    public static (string Name, string World) Split(string key) => key.Split('@') is [var n, var w] ? (n, w) : (key, "");

    public AltGroup? Of(string name, string world) => all.Count == 0 ? null : all.Find(g => g.Who.Contains(Key(name, world)));

    public string Main(string name)
    {
        mains ??= Mains();
        return mains.Count == 0 ? name : mains.GetValueOrDefault(name, name);
    }

    private Dictionary<string, string> Mains()
    {
        var found = all.SelectMany(g => g.Who.Select(w => (Name: Split(w).Name, Main: Split(g.Who[0]).Name)))
            .DistinctBy(p => p.Name)
            .ToDictionary(p => p.Name, p => p.Main);
        foreach (var (was, now) in renames?.Names ?? [])
            found.TryAdd(was, found.GetValueOrDefault(now, now));
        return found;
    }

    public void Changed() => mains = null;

    // With the names they had before.
    public IReadOnlyList<(string Name, string World)> Everyone(string name, string world)
    {
        var who = Of(name, world)?.Who ?? [Key(name, world)];
        return who.Concat(who.SelectMany(w => renames?.Before(w) ?? [])).Distinct().Select(Split).ToList();
    }

    public void Rename(string was, string now)
    {
        foreach (var g in all.Where(g => g.Who.Contains(was)))
            if (Of(Split(now).Name, Split(now).World) is null)
                g.Who[g.Who.IndexOf(was)] = now;
        Unlink(was);
    }

    public IEnumerable<(string Name, string World)> Others(string name, string world) =>
        Of(name, world) is { } g ? g.Who.Where(w => w != Key(name, world)).Select(Split) : [];

    public void Link((string Name, string World) who, (string Name, string World) known)
    {
        if (who == known)
            return;
        var (a, b) = (Of(who.Name, who.World), Of(known.Name, known.World));
        if (a is not null && a == b)
            return;
        if (b is null && a is not null)
            a.Who.Add(Key(known.Name, known.World));
        else
        {
            if (b is null)
                all.Add(b = new AltGroup { Who = [Key(known.Name, known.World)] });
            b.Who.AddRange(a?.Who ?? [Key(who.Name, who.World)]);
            if (a is not null)
                all.Remove(a);
        }

        mains = null;
    }

    // People with the same surname as someone, who are often the same player, and then those with the same first name.
    public static List<(string Name, string World)> Alike((string Name, string World) who, IEnumerable<(string Name, string World)> known)
    {
        var (first, last) = Parts(who.Name);
        return known
            .Where(p => p != who && p.World.Length > 0)
            .Distinct()
            .Select(p => (Who: p, Name: Parts(p.Name)))
            .Where(p => p.Name.Last.Length > 0 && (Same(p.Name.Last, last) || Same(p.Name.First, first)))
            .OrderBy(p => !Same(p.Name.Last, last))
            .ThenBy(p => !Same(p.Name.First, first))
            .ThenBy(p => p.Who.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => p.Who)
            .ToList();

        static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
        static (string First, string Last) Parts(string name) => name.Split(' ') is [var a, var b] ? (a, b) : (name, "");
    }

    public void Unlink(string key)
    {
        foreach (var g in all)
            g.Who.Remove(key);
        all.RemoveAll(g => g.Who.Count < 2);
        mains = null;
    }

    public void Lead(string key)
    {
        if (all.Find(g => g.Who.Contains(key)) is not { } g)
            return;
        g.Who.Remove(key);
        g.Who.Insert(0, key);
        mains = null;
    }

    public void Remove(AltGroup g)
    {
        all.Remove(g);
        mains = null;
    }

    public static (string Name, string World)? Read(string text, string world, Func<string, string?> find)
    {
        var parts = text.Trim().Split('@', StringSplitOptions.TrimEntries);
        if (parts.Length > 2)
            return null;
        var words = parts[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 2 || !words.All(w => w.Length <= 15 && w.All(c => char.IsLetter(c) || c is '\'' or '-')))
            return null;
        var home =
            parts.Length == 2 ? find(parts[1])
            : world.Length > 0 ? world
            : null;
        return home is null ? null : (string.Join(' ', words.Select(w => char.ToUpperInvariant(w[0]) + w[1..])), home);
    }
}
