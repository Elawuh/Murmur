namespace Murmur.Core;

// What you call other players, by "Name@World".
public sealed class Nicknames(Dictionary<string, string> given)
{
    public const int Longest = 24;

    private Dictionary<(string Name, string World), string>? known;

    public IReadOnlyDictionary<string, string> All => given;

    // The world isn't known for names inside a message.
    public string Of(string name, string world)
    {
        if (given.Count == 0)
            return "";
        known ??= Known();
        return known.GetValueOrDefault((name, world), "");
    }

    public void Give(string key, string nickname)
    {
        var tidy = Tidy(nickname);
        if (tidy.Length > 0 && tidy != Alts.Split(key).Name)
            given[key] = tidy;
        else
            given.Remove(key);
        Changed();
    }

    public void Changed() => known = null;

    private Dictionary<(string, string), string> Known()
    {
        var all = given.ToDictionary(g => Alts.Split(g.Key), g => g.Value);
        foreach (var g in given)
            all.TryAdd((Alts.Split(g.Key).Name, ""), g.Value);
        return all;
    }

    // Murmur's own marks are drawn with letters from the private range.
    private static string Tidy(string text)
    {
        var left = string.Concat(text.Where(c => !char.IsControl(c) && c is not (>= '\uE000' and <= '\uF8FF'))).Trim();
        if (left.Length <= Longest)
            return left;
        var end = char.IsHighSurrogate(left[Longest - 1]) ? Longest - 1 : Longest;
        return left[..end].TrimEnd();
    }
}
