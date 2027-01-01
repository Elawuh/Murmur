namespace Murmur.Core;

// In the list where actions and macros are made, to keep them in order. It changes nothing about what they do.
[Serializable]
public sealed class ActionFolder
{
    public string Id = "";
    public string Name = "";
    public bool Macro;
    public bool Closed;
}

public static class ActionFolders
{
    public static ActionFolder Add(List<ActionFolder> all, bool macro)
    {
        var n = 1;
        while (all.Exists(f => f.Id == "folder" + n))
            n++;
        var folder = new ActionFolder { Id = "folder" + n, Macro = macro };
        all.Add(folder);
        return folder;
    }

    public static ActionFolder? Of(List<ActionFolder> all, CustomCommand c) =>
        c.Folder.Length == 0 ? null : all.Find(f => f.Id == c.Folder && f.Macro == c.Macro);

    // Next to another one, or after all of them. Actions and macros are in the same list.
    public static void Put(List<CustomCommand> all, CustomCommand c, ActionFolder? folder, CustomCommand? next = null, bool after = false)
    {
        if (next == c || !all.Remove(c))
            return;
        c.Folder = folder?.Id ?? "";
        var at = next is null ? -1 : all.IndexOf(next);
        all.Insert(at < 0 ? all.Count : at + (after ? 1 : 0), c);
    }

    public static void Place(List<ActionFolder> all, ActionFolder f, ActionFolder next, bool after)
    {
        if (f != next && all.Remove(f))
            all.Insert(all.IndexOf(next) + (after ? 1 : 0), f);
    }

    // What was in it stays.
    public static void Remove(List<ActionFolder> all, List<CustomCommand> actions, ActionFolder f)
    {
        all.Remove(f);
        foreach (var c in actions)
            if (c.Folder == f.Id)
                c.Folder = "";
    }
}
