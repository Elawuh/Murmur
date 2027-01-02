using Murmur.Core;
using Murmur.Text;

namespace Murmur.Store;

// All loaded messages plus unread counts. Main thread only.
public sealed class MessageStore
{
    public const int MaxPerConv = 2000;
    private const int MostClosed = 200;

    // A macro can wait a little between its lines.
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(4);

    private readonly Dictionary<string, List<ChatMessage>> convs = [];
    private readonly Dictionary<(string Conv, string Kind), int> unread = [];
    private readonly Dictionary<(string Conv, string Kind), (ChatMessage Message, int Order)> firstUnread = [];
    private readonly Dictionary<string, List<ChatMessage>> mixed = [];
    private IReadOnlyList<CustomTab> tabs = [];

    // Never changed in place, because it is read in the background as well.
    private Dictionary<string, List<string>> folders = [];
    private readonly Dictionary<string, int> versions = [];
    private readonly List<ChatMessage> home = [],
        mentions = [];
    private readonly List<ChatMessage> newMentions = [];
    private readonly List<ChatMessage> pinned = [];
    private readonly List<(string Name, string World)> people = [];
    public Func<ChatMessage, bool> Skips = _ => false;
    public Action<string> Talks = _ => { };
    public Dictionary<string, DateTime> Closed = [];

    // Brought back by hand. There may be nothing loaded for them.
    private readonly Dictionary<string, DateTime> reopened = [];

    private int numbers;

    public int Epoch { get; private set; }

    public int Total { get; private set; }

    public IReadOnlyList<(string Name, string World)> People => people;

    // Everyone with a message here, or read from further back.
    private readonly HashSet<(string Name, string World)> writers = [];

    public bool HasFrom(string name, string world) => writers.Contains((name, world));

    public void Wrote(ChatMessage m)
    {
        if (m.Name.Length > 0)
            writers.Add((m.Name, m.World));
    }

    public (string Name, string World)? LastTeller { get; private set; }

    // The chat of whoever wrote the newest tell since then.
    public string? LastTell(DateTime since)
    {
        string? found = null;
        foreach (var (conv, all) in convs)
            if (
                Convs.IsTell(conv)
                && !Closed.ContainsKey(conv)
                && all.FindLast(m => !m.Mine && !Skips(m)) is { } last
                && last.Time >= since
            )
                (found, since) = (conv, last.Time);
        return found;
    }

    public IEnumerable<string> Tells =>
        convs
            .Where(c => Convs.IsTell(c.Key) && c.Value.Count > 0)
            .Select(c => c.Key)
            .Concat(reopened.Keys)
            .Distinct()
            .Where(c => !Closed.ContainsKey(c))
            .OrderByDescending(Newest);

    private DateTime Newest(string tell)
    {
        var said = Get(tell) is [.., var last] ? last.Time : default;
        return reopened.TryGetValue(tell, out var at) && at > said ? at : said;
    }

    public Dictionary<string, DateTime> OpenTells() => Tells.Take(MostClosed).ToDictionary(c => c, Newest);

    // Still has its tab, from before anything that was loaded.
    public void KeepOpen(string tell, DateTime at)
    {
        if (!Closed.ContainsKey(tell) && Get(tell).Count == 0)
            reopened[tell] = at;
    }

    public IEnumerable<string> Linkshells =>
        convs.Where(c => Convs.IsLinkshell(c.Key) && c.Value.Count > 0).Select(c => c.Key).Order(StringComparer.Ordinal);

    public int Version(string conv) => versions.GetValueOrDefault(conv);

    public IReadOnlyList<ChatMessage> Get(string conv) =>
        conv == Convs.Home ? home
        : conv == Convs.Mentions ? mentions
        : conv == Convs.Pinned ? pinned
        : mixed.TryGetValue(conv, out var t) ? t
        : convs.TryGetValue(conv, out var l) ? l
        : [];

    // Never changed in place, because it is read in the background as well.
    private HashSet<string> homeFrom = [.. Sources.AtFirst];

    public bool InHome(string kind) => Kind.Has(homeFrom, kind);

    public IReadOnlyCollection<string> HomeFrom => homeFrom;

    // Popouts whose tells aren't in Home and the tabs as well.
    private HashSet<string> apart = [];

    // False when they are the same as before.
    public bool SetApart(IEnumerable<string> popouts)
    {
        var now = popouts.ToHashSet();
        if (apart.SetEquals(now))
            return false;
        apart = now;
        SetTabs(tabs);
        SetHome(homeFrom);
        return true;
    }

    public bool Apart(string conv)
    {
        if (apart.Count == 0 || !Convs.IsTell(conv))
            return false;
        foreach (var p in apart)
        {
            if (p == conv)
                return true;
            foreach (var c in InFolder(p))
                if (c == conv || c == Convs.AnyTell)
                    return true;
        }

        return false;
    }

    public void SetHome(IEnumerable<string> sources)
    {
        homeFrom = sources.ToHashSet();
        home.Clear();
        home.AddRange(InOrder(convs.SelectMany(c => c.Value).Where(m => InHome(m.Kind) && !Apart(m.Conv))).TakeLast(MaxPerConv));
        versions[Convs.Home] = Version(Convs.Home) + 1;
    }

    // A tell is meant for you anyway.
    public static bool IsMention(ChatMessage m) => m.Mention && !Convs.IsTell(m.Conv);

    public int Unread(string conv)
    {
        if (conv == Convs.Mentions)
            return newMentions.Count;
        if (conv == Convs.Home)
            return 0;
        var n = 0;
        foreach (var (k, v) in unread)
            if (Covers(conv, k.Conv, k.Kind))
                n += v;
        return n;
    }

    public ChatMessage? MarkRead(params IEnumerable<string> views)
    {
        if (unread.Count == 0)
            return null;
        if (views.Contains(Convs.Mentions))
        {
            var oldest = newMentions.FirstOrDefault();
            newMentions.Clear();
            return oldest;
        }

        if (newMentions.Count > 0)
            for (var i = newMentions.Count - 1; i >= 0; i--)
                if (AnyCovers(views, newMentions[i].Conv, newMentions[i].Kind))
                    newMentions.RemoveAt(i);
        (ChatMessage Message, int Order)? first = null;
        // Removing is fine while going through a dictionary.
        foreach (var k in unread.Keys)
        {
            if (!AnyCovers(views, k.Conv, k.Kind))
                continue;
            unread.Remove(k);
            if (firstUnread.Remove(k, out var f) && (first is null || f.Order < first.Value.Order))
                first = f;
        }

        return first?.Message;
    }

    private bool AnyCovers(IEnumerable<string> views, string conv, string kind)
    {
        foreach (var v in views)
            if (Covers(v, conv, kind))
                return true;
        return false;
    }

    public void MarkUnread(ChatMessage m)
    {
        var k = (m.Conv, m.Kind);
        unread[k] = unread.GetValueOrDefault(k) + 1;
        firstUnread.TryAdd(k, (m, Total));
        if (IsMention(m))
            newMentions.Add(m);
    }

    // Asked many times a frame, so without lambdas, which would create an object each time.
    public bool Covers(string view, string conv, string kind)
    {
        if (view == conv && !(Kind.IsPlugin(kind) && Convs.IsEvents(conv)))
            return true;
        if (view == Convs.Home)
            return InHome(kind) && !Apart(conv);
        if (view == Convs.AnyTell)
            return Convs.IsTell(conv);
        if (Convs.IsTab(view))
        {
            foreach (var t in tabs)
                if (t.Id == view)
                    return t.Has(kind) && !Apart(conv);
            return false;
        }

        if (Convs.IsFolder(view))
            foreach (var c in InFolder(view))
                if (Covers(c, conv, kind))
                    return true;
        return false;
    }

    public IReadOnlyList<string> InFolder(string folder) => folders.GetValueOrDefault(folder) ?? [];

    private bool Shows(string folder, ChatMessage m) =>
        Covers(folder, m.Conv, m.Kind) || (IsMention(m) && InFolder(folder).Contains(Convs.Mentions));

    public IEnumerable<ChatMessage> Written() =>
        (convs.GetValueOrDefault(Convs.Alerts) ?? []).Concat(convs.GetValueOrDefault(Convs.Log) ?? []);

    // The names a plugin goes by in front of what it writes.
    public Func<string, IEnumerable<string>> NamesOf = id => [id];

    // By those names. Never changed in place, because it is read in the background as well.
    private Dictionary<string, string> own = [];

    public void Claim(ChatMessage m) =>
        m.Own = own is { Count: > 0 } o && m.PluginTag.Length > 0 ? o.GetValueOrDefault(Text.PluginTag.Key(m.PluginTag), "") : "";

    private void ClaimAll()
    {
        var before = own;
        own = tabs.SelectMany(t => t.From)
            .Where(Kind.IsPlugin)
            .Distinct()
            .SelectMany(f => NamesOf(f[Kind.FromPlugin.Length..]).Select(n => (Name: Text.PluginTag.Key(n), From: f)))
            .DistinctBy(f => f.Name)
            .ToDictionary(f => f.Name, f => f.From);
        if (before.Count == 0 && own.Count == 0)
            return;
        foreach (var conv in new[] { Convs.Alerts, Convs.Log })
        {
            var all = convs.GetValueOrDefault(conv) ?? [];
            all.ForEach(Claim);
            versions[conv] = Version(conv) + 1;
            if (own.Count > 0)
                mixed[conv] = all.Where(m => m.Own.Length == 0).ToList();
        }

        foreach (var k in unread.Keys.Where(k => Kind.IsPlugin(k.Kind) && !own.ContainsValue(k.Kind)).ToList())
        {
            unread.Remove(k);
            firstUnread.Remove(k);
        }

        // Home may have had some of them, or gets them back.
        SetHome(homeFrom);
    }

    public void SetTabs(IReadOnlyList<CustomTab> now)
    {
        tabs = now;
        mixed.Clear();
        ClaimAll();
        foreach (var t in tabs)
        {
            mixed[t.Id] = InOrder(convs.SelectMany(c => c.Value).Where(m => t.Has(m.Kind) && !Apart(m.Conv))).TakeLast(MaxPerConv).ToList();
            versions[t.Id] = Version(t.Id) + 1;
        }

        FillFolders();
    }

    // False when they are the same as before.
    public bool SetFolders(IReadOnlyCollection<TabFolder> now)
    {
        if (now.Count == folders.Count && now.All(f => folders.TryGetValue(f.Key(), out var had) && had.SequenceEqual(f.Tabs)))
            return false;
        foreach (var key in folders.Keys)
            mixed.Remove(key);
        folders = now.ToDictionary(f => f.Key(), f => f.Tabs.ToList());
        FillFolders();
        return true;
    }

    private void FillFolders()
    {
        foreach (var key in folders.Keys)
        {
            mixed[key] = InOrder(convs.SelectMany(c => c.Value).Where(m => Shows(key, m))).TakeLast(MaxPerConv).ToList();
            versions[key] = Version(key) + 1;
        }
    }

    private static IEnumerable<ChatMessage> InOrder(IEnumerable<ChatMessage> all) => all.OrderBy(m => m.Time).ThenBy(m => m.Number);

    public void Add(ChatMessage m)
    {
        m.Number = ++numbers;
        Claim(m);
        if (m.Conv != Convs.Battle)
            Total++;
        if (Closed.TryGetValue(m.Conv, out var until))
        {
            if (Wakes(m, until))
                Closed.Remove(m.Conv);
            else if (m.Time > until)
                Closed[m.Conv] = m.Time;
        }
        if (!convs.TryGetValue(m.Conv, out var list))
            convs[m.Conv] = list = [];
        if (m.Translation is { } translation)
        {
            m.Of ??= Newest(list, translation, m.Text, m.Time);
            m.Of?.Translated = m;
        }

        Wrote(m);
        Push(list, m);
        if (m.Own.Length == 0 && mixed.TryGetValue(m.Conv, out var rest))
            Push(rest, m);
        versions[m.Conv] = Version(m.Conv) + 1;
        var aside = Apart(m.Conv);
        if (InHome(m.Kind) && !aside)
        {
            Push(home, m);
            versions[Convs.Home] = Version(Convs.Home) + 1;
        }

        if (IsMention(m))
        {
            Push(mentions, m);
            versions[Convs.Mentions] = Version(Convs.Mentions) + 1;
        }

        foreach (var tab in tabs)
        {
            if (aside || !tab.Has(m.Kind))
                continue;
            Push(mixed[tab.Id], m);
            versions[tab.Id] = Version(tab.Id) + 1;
        }

        foreach (var key in folders.Keys)
        {
            if (!Shows(key, m))
                continue;
            Push(mixed[key], m);
            versions[key] = Version(key) + 1;
        }

        if (m.Name.Length == 0 || m.Conv == Convs.Battle)
            return;
        if (!m.Mine)
            Talks(m.Name);
        if (Convs.IsTell(m.Conv) && !m.Mine && !Skips(m))
            LastTeller = (m.Name, m.World);
        if (m.Mine && !Convs.IsTell(m.Conv))
            return;
        var who = Convs.IsTell(m.Conv) && Convs.ReplyTarget(m.Conv) is { } t ? (t.Name, t.World) : (m.Name, m.World);
        people.Remove(who);
        people.Insert(0, who);
        if (people.Count > 200)
            people.RemoveAt(200);
    }

    private static void Push(List<ChatMessage> l, ChatMessage m)
    {
        l.Add(m);
        // Trim in chunks: removing one from the front on every message would copy the list each time.
        if (l.Count > MaxPerConv + 200)
            l.RemoveRange(0, 200);
    }

    // Whether it opens a closed tell again. A late translation doesn't, nor does what you sent just before closing it.
    private bool Wakes(ChatMessage m, DateTime until) =>
        m.Translation is null
        && (m.Old ? m.Time > until : !(m.Mine && hidden.TryGetValue(m.Conv, out var at) && (DateTime.Now - at).Duration() < OnItsWay));

    private static readonly TimeSpan OnItsWay = TimeSpan.FromSeconds(3);

    // By the clock of this computer. The messages go by the server's, which can be ahead.
    private readonly Dictionary<string, DateTime> hidden = [];

    // Out of the list, with its messages kept, until someone writes in it or it is opened again.
    public void HideTell(string conv, DateTime now)
    {
        MarkRead(conv);
        hidden[conv] = now;
        Closed[conv] = Get(conv) is [.., var last] && last.Time > now ? last.Time : now;
        reopened.Remove(conv);
        if (Closed.Count > MostClosed)
            Closed.Remove(Closed.MinBy(c => c.Value).Key);
    }

    public void ShowTell(string conv) => Closed.Remove(conv);

    public void Reopen(string conv, DateTime now)
    {
        Closed.Remove(conv);
        reopened[conv] = now;
    }

    // A tell with someone who has another name now.
    public void Rename(string was, string now)
    {
        if (reopened.Remove(was, out var at))
            reopened[now] = at;
        if (!convs.Remove(was, out var old))
            return;
        foreach (var m in old)
            m.Conv = now;
        convs[now] = InOrder(old.Concat(Get(now))).TakeLast(MaxPerConv).ToList();
        foreach (var k in unread.Keys.Where(k => k.Conv == was).ToList())
        {
            unread.Remove(k, out var n);
            unread[(now, k.Kind)] = unread.GetValueOrDefault((now, k.Kind)) + n;
            if (firstUnread.Remove(k, out var first))
                firstUnread.TryAdd((now, k.Kind), first);
        }

        foreach (var c in new[] { was, now, Convs.Home }.Concat(tabs.Select(t => t.Id)).Concat(folders.Keys))
            versions[c] = Version(c) + 1;
        var (from, to) = (Convs.ReplyTarget(was)!, Convs.ReplyTarget(now)!);
        if (people.Remove((from.Name, from.World)) && !people.Contains((to.Name, to.World)))
            people.Insert(0, (to.Name, to.World));
        if (LastTeller == (from.Name, from.World))
            LastTeller = (to.Name, to.World);
    }

    // What was said along with it, like the other lines of a macro.
    public List<ChatMessage> Together(ChatMessage m)
    {
        var all = (convs.GetValueOrDefault(m.Conv) ?? [])
            .Where(o => o.Type == m.Type && o.Mine == m.Mine && o.Name == m.Name && o.World == m.World)
            .ToList();
        var (from, to) = (all.IndexOf(m), all.IndexOf(m) + 1);
        if (from < 0)
            return [m];
        while (from > 0 && all[from].Time - all[from - 1].Time <= Pause)
            from--;
        while (to < all.Count && all[to].Time - all[to - 1].Time <= Pause)
            to++;
        return all[from..to];
    }

    public void Pin(IEnumerable<ChatMessage> which) =>
        Pins([.. pinned.Where(m => m.IsNote), .. InOrder(pinned.Where(m => !m.IsNote).Union(which))]);

    // Above what was said.
    public void PinNotes(IEnumerable<ChatMessage> notes) => Pins([.. notes, .. pinned.Where(m => !m.IsNote)]);

    public void Unpin(IEnumerable<ChatMessage> which) => Pins(pinned.Except(which).ToList());

    public void UnpinAll() => Pins([]);

    private void Pins(List<ChatMessage> now)
    {
        pinned.Clear();
        pinned.AddRange(now);
        versions[Convs.Pinned] = Version(Convs.Pinned) + 1;
    }

    public void Close(string conv)
    {
        MarkRead(conv);
        convs.Remove(conv);
        versions[conv] = Version(conv) + 1;
    }

    public void Clear()
    {
        convs.Clear();
        reopened.Clear();
        unread.Clear();
        firstUnread.Clear();
        home.Clear();
        mentions.Clear();
        newMentions.Clear();
        pinned.RemoveAll(m => !m.IsNote);
        foreach (var t in mixed.Values)
            t.Clear();
        people.Clear();
        writers.Clear();
        versions.Clear();
        LastTeller = null;
        Epoch++;
    }

    public List<ChatMessage> From(string name, string world, int max) => From([(name, world)], max);

    public List<ChatMessage> From(IReadOnlyList<(string Name, string World)> who, int max)
    {
        var tells = who.Select(w => Convs.Tell(w.Name, w.World)).ToHashSet();
        return convs
            .Where(c => c.Key != Convs.Battle)
            .SelectMany(c => c.Value)
            .Where(m => tells.Contains(m.Conv) || who.Any(w => m.Name == w.Name && (w.World.Length == 0 || m.World == w.World)))
            .OrderBy(m => m.Time)
            .ThenBy(m => m.Number)
            .TakeLast(max)
            .ToList();
    }

    // The newest message it can be of. None if that is long ago, or Babel has a tab of its own.
    public ChatMessage? Translated(Translation t, string text, DateTime now)
    {
        if (tabs.Any(tab => tab.From.Contains(Kind.FromPlugin + Translation.Babel)))
            return null;
        return convs
            .Where(c => !Convs.IsEvents(c.Key))
            .Select(c => Newest(c.Value, t, text, now))
            .OfType<ChatMessage>()
            .MaxBy(m => (Translation.Repeats(text, m), m.Number));
    }

    private static ChatMessage? Newest(List<ChatMessage> list, Translation t, string text, DateTime now)
    {
        ChatMessage? found = null;
        for (var i = list.Count - 1; i >= 0 && now - list[i].Time < TimeSpan.FromHours(1); i--)
        {
            if (!t.IsOf(list[i]))
                continue;
            if (Translation.Repeats(text, list[i]))
                return list[i];
            found ??= list[i];
        }

        return found;
    }

    public static List<ChatMessage> Search(
        IEnumerable<ChatMessage> among,
        string q,
        int max,
        IReadOnlySet<(string Name, string World)>? named = null
    ) => among.Where(m => Matches(m, q, named)).TakeLast(max).ToList();

    private static bool Matches(ChatMessage m, string q, IReadOnlySet<(string Name, string World)>? named) =>
        Nicknames.In(named, m.Name, m.World, m.Text)
        || m.Text.Contains(q, StringComparison.OrdinalIgnoreCase)
        || m.Name.Contains(q, StringComparison.OrdinalIgnoreCase);

    public List<ChatMessage> Search(string q, int max, bool battle = false, IReadOnlySet<(string Name, string World)>? named = null) =>
        convs
            .Where(c => c.Key == Convs.Battle == battle)
            .SelectMany(c => c.Value)
            .Where(m => Matches(m, q, named))
            .OrderBy(m => m.Time)
            .ThenBy(m => m.Number)
            .TakeLast(max)
            .ToList();
}
