namespace Murmur.Core;

// One somebody put on the bar along the top: a line to send, or a folder with more of them.
[Serializable]
public sealed class BarButton
{
    public string Id = "";
    public string Name = "";
    public string Line = "";

    // One of Murmur's own buttons. Those are here only while they are in a folder.
    public string Tool = "";

    // One with a line of its own does that on a click, and opens from an arrow next to it.
    public bool Folder;
    public List<BarButton> Items = [];

    // What can go after its command is behind the arrow as well.
    public bool Arguments;

    // Except for these. The words are ones somebody added to it.
    public List<string> Without = [],
        Words = [];

    // Without one it has the icon of what it does.
    public int Icon;
    public uint Colour;

    // Instead of an icon: a letter or two, or the picture of an emote or plugin by its command, or of a file.
    public string Letters = "";
    public string Face = "";

    // The player's own characters it is for, by name: a world can change. Nobody means all of them.
    public List<string> For = [];

    // In the list where buttons are made, what is in it is hidden.
    public bool Closed;
}

public static class BarButtons
{
    public static bool OnlyOpens(BarButton b) => b.Folder && b.Line.Trim().Length == 0;

    public const string Own = "own";
    public const string Others = "others";

    public static bool IsFor(BarButton b, string name) => b.For.Count == 0 || b.For.Contains(name);

    // Those of other characters go into a folder at the end, unless that is all there is.
    public static IReadOnlyList<BarButton> Showing(List<BarButton> items, string name, bool hide)
    {
        if (name.Length == 0 || items.TrueForAll(b => IsFor(b, name)))
            return items;
        var mine = items.FindAll(b => IsFor(b, name));
        if (hide)
            return mine;
        var rest = items.FindAll(b => !IsFor(b, name));
        return mine.Count == 0
            ? rest
            :
            [
                .. mine,
                new BarButton
                {
                    Id = Others,
                    Name = "Other characters",
                    Folder = true,
                    Items = rest,
                },
            ];
    }

    public static IEnumerable<BarButton> All(List<BarButton> bar) => bar.SelectMany(b => All(b.Items).Prepend(b));

    public static BarButton Add(List<BarButton> bar, BarButton b, BarButton? folder = null)
    {
        var n = 1;
        while (All(bar).Any(o => o.Id == Own + n))
            n++;
        b.Id = Own + n;
        (folder?.Items ?? bar).Add(b);
        return b;
    }

    public static bool Shows(BarButton b, string argument) => b.Arguments && !b.Without.Contains(argument.Trim());

    public static void KeepArguments(BarButton b, IEnumerable<string> known, Func<string, bool> wanted)
    {
        var all = known.ToList();
        var without = all.Where(k => !wanted(k)).Select(k => k.Trim()).Distinct().ToList();
        b.Arguments = without.Count < all.Count || b.Words.Count > 0;
        b.Without = without;
    }

    public static void AddWords(BarButton b, string text)
    {
        foreach (var word in text.Split([',', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            if (!b.Words.Contains(word))
                b.Words.Add(word);
        b.Arguments |= b.Words.Count > 0;
    }

    public static void IntoFolder(List<BarButton> bar, BarButton b)
    {
        var first = new BarButton
        {
            Line = b.Line,
            Arguments = b.Arguments,
            Without = b.Without,
            Words = b.Words,
        };
        Add(bar, first, b);
        b.Items.Remove(first);
        b.Items.Insert(0, first);
        (b.Folder, b.Line, b.Arguments, b.Without, b.Words) = (true, "", false, [], []);
    }

    public static BarButton? FolderOf(List<BarButton> bar, BarButton b) => All(bar).FirstOrDefault(f => f.Items.Contains(b));

    // Asked for every button of every frame.
    public static BarButton? HasTool(List<BarButton> bar, string tool)
    {
        foreach (var b in bar)
        {
            if (b.Tool == tool)
                return b;
            if (HasTool(b.Items, tool) is { } inside)
                return inside;
        }

        return null;
    }

    // Not into itself.
    public static bool Fits(BarButton b, BarButton? folder) =>
        folder is null || (folder.Folder && folder != b && !All(b.Items).Contains(folder));

    public static void Put(List<BarButton> bar, BarButton b, BarButton? folder)
    {
        if (!Fits(b, folder) || FolderOf(bar, b) == folder)
            return;
        Remove(bar, b);
        // Murmur's own go back to where they were.
        if (folder is not null || b.Tool.Length == 0)
            (folder?.Items ?? bar).Add(b);
    }

    // Before what is at that place now.
    public static void Place(List<BarButton> bar, BarButton b, BarButton? folder, int at)
    {
        if (!Fits(b, folder))
            return;
        var (from, to) = (FolderOf(bar, b)?.Items ?? bar, folder?.Items ?? bar);
        if (from == to && from.IndexOf(b) is >= 0 and var was && was < at)
            at--;
        from.Remove(b);
        if (folder is not null || b.Tool.Length == 0)
            to.Insert(Math.Clamp(at, 0, to.Count), b);
    }

    public static void Remove(List<BarButton> bar, BarButton b) => (FolderOf(bar, b)?.Items ?? bar).Remove(b);

    public static void Shift(List<BarButton> bar, BarButton b, int by)
    {
        var list = FolderOf(bar, b)?.Items ?? bar;
        var to = list.IndexOf(b) + by;
        if (to < 0 || to >= list.Count)
            return;
        list.Remove(b);
        list.Insert(to, b);
    }

    // An action got another name.
    public static void Renamed(List<BarButton> bar, string from, string to)
    {
        if (from.Length == 0 || to.Length == 0)
            return;
        foreach (var b in All(bar))
            if (b.Line == "/" + from || b.Line.StartsWith($"/{from} ", StringComparison.Ordinal))
                b.Line = "/" + to + b.Line[(from.Length + 1)..];
    }
}
