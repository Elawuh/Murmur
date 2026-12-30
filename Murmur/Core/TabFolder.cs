namespace Murmur.Core;

// Tabs somebody put together. It shows wherever one of them does, in the main window and in popouts.
[Serializable]
public sealed class TabFolder
{
    public string Id = "";
    public string Name = "";
    public bool Folded;

    // Without these it is a folder with its first letter, in the colour of the other small icons.
    public int Icon;
    public uint Colour;
    public List<string> Tabs = [];

    // Not to be tidied away while it is empty.
    public bool Kept;

    public string Key() => Convs.Folder + Id;

    // Looked at by the serializer. Tells come and go.
    public bool ShouldSerializeTabs() => Id != Convs.Tells;
}

public static class TabFolders
{
    // One line of a list: the name of a folder, or a tab. The ones in a folder that is closed take no room.
    public readonly record struct Row(TabFolder? Folder, string Conv, bool Hidden)
    {
        public bool IsHead => Conv.Length == 0;
    }

    // Where a tab would go: into a folder, or to a place among everything else. A closed folder takes it on letting go.
    public readonly record struct Spot(TabFolder? Folder, int At, bool Closed);

    public static TabFolder? Of(List<TabFolder> all, string conv) => all.Find(f => f.Tabs.Contains(conv));

    public static TabFolder Add(List<TabFolder> all, string name, string conv)
    {
        var n = 1;
        while (all.Exists(f => f.Id == n.ToString()))
            n++;
        var folder = new TabFolder { Id = n.ToString(), Name = name };
        Put(all, folder, conv);
        all.Add(folder);
        return folder;
    }

    // Among the ones that can be seen now, or at the end.
    public static void Put(List<TabFolder> all, TabFolder? folder, string conv, IReadOnlyList<string>? others = null, int at = 0)
    {
        foreach (var f in all)
            f.Tabs.Remove(conv);
        if (folder is null)
            return;
        if (others is not { Count: > 0 })
            folder.Tabs.Add(conv);
        else
            folder.Tabs.Insert(at == 0 ? folder.Tabs.IndexOf(others[0]) : folder.Tabs.IndexOf(others[at - 1]) + 1, conv);
    }

    // A folder is where the first of its tabs would be.
    public static List<Row> Rows(IEnumerable<string> tabs, List<TabFolder> all)
    {
        var rows = new List<Row>();
        var shown = tabs.ToList();
        var done = new HashSet<TabFolder>();
        foreach (var conv in shown)
            if (all.Count == 0 || Of(all, conv) is not { } folder)
                rows.Add(new Row(null, conv, false));
            else if (done.Add(folder))
            {
                rows.Add(new Row(folder, "", false));
                rows.AddRange(folder.Tabs.Where(shown.Contains).Select(c => new Row(folder, c, folder.Folded)));
            }

        return rows;
    }

    // Middle is where a line is now, and half is half as tall as one.
    public static Spot Where(List<Row> rows, Func<Row, float> middle, float half, string conv, float y)
    {
        foreach (var head in rows.Where(r => r.IsHead))
        {
            var inside = rows.Where(r => r.Folder == head.Folder && r is { IsHead: false, Hidden: false }).ToList();
            var (top, bottom) = (middle(head) - half, middle(inside.Count > 0 ? inside[^1] : head) + half);
            if (y < top || y >= bottom)
                continue;
            return new Spot(head.Folder, inside.Count(r => r.Conv != conv && middle(r) < y), head.Folder!.Folded);
        }

        // Everything else, with a folder as one thing.
        return new Spot(null, rows.Count(r => (r.IsHead || r.Folder is null) && r.Conv != conv && middle(r) < y), false);
    }

    // The same tabs with one of them somewhere else among the folders and the ones in none.
    public static List<string> Move(List<string> tabs, List<TabFolder> all, string conv, int at)
    {
        var rows = Rows(tabs.Where(c => c != conv), all);
        var parts = rows.Where(r => r.IsHead || r.Folder is null)
            .Select(r => r.IsHead ? rows.Where(o => o.Folder == r.Folder && !o.IsHead).Select(o => o.Conv).ToList() : [r.Conv])
            .ToList();
        parts.Insert(Math.Clamp(at, 0, parts.Count), [conv]);
        return parts.SelectMany(p => p).ToList();
    }

    public static void Tidy(List<TabFolder> all) => all.RemoveAll(f => f.Tabs.Count == 0 && !f.Kept);
}
