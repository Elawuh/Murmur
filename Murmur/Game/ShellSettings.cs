using Murmur.Core;

namespace Murmur.Game;

// Settings and popouts go by a linkshell's number. This moves them along with the linkshell itself, to another
// character or after its number changed.
public sealed class ShellSettings(Plugin plugin)
{
    // Right after logging in the game may know only some of them, or none.
    private const int Sure = 2,
        SureOfNone = 10;

    private static readonly string[] Numbers = [.. Sources.All.Where(Convs.IsLinkshell)];

    private Dictionary<string, string> now = [],
        reading = [];
    private int times;
    private bool settled;
    private bool fresh;

    // Which one each number is, once that is known.
    public IReadOnlyDictionary<string, string>? Now => settled ? now : null;

    private string Key(string conv) =>
        UI.Names.LinkshellName(conv) is var name && conv[0] == 'c' ? "cw:" + name : $"ls:{name}@{plugin.HomeWorld}";

    public void LoggedOut()
    {
        Keep();
        (now, reading, times, settled, fresh) = ([], [], 0, false, false);
    }

    public void Update(IEnumerable<string> shells)
    {
        var all = shells.ToList();
        if (all.Exists(c => UI.Names.LinkshellName(c).Length == 0))
            return;
        var read = all.ToDictionary(c => c, Key);
        times = Same(read, reading) ? times + 1 : 1;
        reading = read;
        if ((settled && Same(read, now)) || times < (read.Count == 0 ? SureOfNone : Sure))
            return;
        Swap(read);
    }

    private static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(p => b.GetValueOrDefault(p.Key) == p.Value);

    // Before anything is written.
    public void Keep()
    {
        var c = plugin.Config;
        foreach (var (conv, key) in now)
            c.Shells[key] = OwnShell.Take(c, conv);
        // Empty here, but not on another character.
        foreach (var f in c.Folders)
            f.Kept = c.Shells.Values.Any(s => s.In.ContainsKey(f.Key()));
        // A new tab or folder can get the number of one that was deleted.
        var there = c.Folders.Select(f => f.Key()).Concat(c.Tabs.Select(t => t.Id)).ToHashSet();
        foreach (var s in c.Shells.Values.Concat(c.ShellsBefore?.Values ?? Enumerable.Empty<OwnShell>()))
        foreach (var gone in s.In.Keys.Where(k => (Convs.IsTab(k) || Convs.IsFolder(k)) && !there.Contains(k)).ToList())
            s.In.Remove(gone);
    }

    private void Swap(Dictionary<string, string> read)
    {
        var c = plugin.Config;
        Keep();
        // From when all characters shared these. Each starts with that, so that nobody loses anything.
        c.ShellsBefore ??= Numbers.ToDictionary(n => n, n => OwnShell.Take(c, n));
        fresh |= !c.ShellCharacters.Contains(plugin.Character);
        var before = fresh ? c.ShellsBefore : [];
        foreach (var conv in Numbers)
        {
            var own = read.TryGetValue(conv, out var key) ? c.Shells.GetValueOrDefault(key) ?? before.GetValueOrDefault(conv) : null;
            (own ?? OwnShell.New).Put(c, conv);
        }

        if (read.Count > 0 && c.TellPopouts.GetValueOrDefault(plugin.Character)?.Shells is { } was)
            Renumber(c, was, read);
        (now, settled) = (read, true);
        if (read.Count > 0 && !c.ShellCharacters.Contains(plugin.Character))
            c.ShellCharacters.Add(plugin.Character);
        plugin.ShellsChanged();
    }

    private static void Renumber(Configuration c, Dictionary<string, string> was, Dictionary<string, string> read)
    {
        var to = c
            .Popouts.Where(p => was.ContainsKey(p) && read.GetValueOrDefault(p) != was[p])
            .Select(p => (Old: p, New: read.FirstOrDefault(r => r.Value == was[p]).Key))
            .Where(p => p.New is not null)
            .ToDictionary(p => p.Old, p => p.New);
        if (to.Count == 0)
            return;
        // One that is gone makes room for the one that got its number.
        var gone = to.Values.Except(to.Keys).ToHashSet();
        List<string> Moved(IEnumerable<string> tabs) => [.. tabs.Where(t => !gone.Contains(t)).Select(t => to.GetValueOrDefault(t, t))];
        var popouts = Moved(c.Popouts);
        c.Popouts.Clear();
        c.Popouts.AddRange(popouts);
        foreach (var part in c.Docks.SelectMany(d => d.Root.Leaves()))
            (part.Tabs, part.Open) = (Moved(part.Tabs), to.GetValueOrDefault(part.Open, part.Open));
    }
}
