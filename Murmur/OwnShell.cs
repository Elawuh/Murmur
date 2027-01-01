namespace Murmur;

// What was set for one linkshell. The game numbers them, and the same number is another one on another character.
[Serializable]
public sealed class OwnShell
{
    private const string Home = "home";

    public uint? Colour;

    // The lists it is in, and where in them.
    public Dictionary<string, int> In = [];

    public static OwnShell New => new() { In = { [Home] = int.MaxValue } };

    private static IEnumerable<(string Name, List<string> List)> Lists(Configuration c) =>
        new[]
        {
            (Home, c.HomeFrom ??= []),
            ("quiet", c.QuietShells),
            ("hidden", c.HiddenTabs),
            ("flash", c.FlashFor),
            ("no text box", c.NoTextBox),
            ("opens", c.OpensFor),
        }
            .Concat(c.Folders.Select(f => (f.Key(), f.Tabs)))
            .Concat(c.Tabs.Select(t => (t.Id, t.From)));

    public static OwnShell Take(Configuration c, string conv)
    {
        var own = new OwnShell { Colour = c.Colours.TryGetValue(conv, out var colour) ? colour : null };
        foreach (var (name, list) in Lists(c))
            if (list.IndexOf(conv) is >= 0 and var at)
                own.In[name] = at;
        return own;
    }

    public void Put(Configuration c, string conv)
    {
        if (Colour is { } colour)
            c.Colours[conv] = colour;
        else
            c.Colours.Remove(conv);
        foreach (var (name, list) in Lists(c))
        {
            var had = list.IndexOf(conv);
            if (!In.TryGetValue(name, out var at))
                list.RemoveAll(l => l == conv);
            else if (had < 0)
                list.Insert(Math.Min(at, list.Count), conv);
        }
    }
}
