using Murmur.Core;

namespace Murmur.Store;

// All loaded messages plus unread counts. Main thread only.
public sealed class MessageStore
{
    private const int MaxPerConv = 2000,
        MostClosed = 200;

    private readonly Dictionary<string, List<ChatMessage>> convs = [];
    private readonly Dictionary<(string Conv, string Source), int> unread = [];
    private readonly Dictionary<(string Conv, string Source), (ChatMessage Message, int Order)> firstUnread = [];
    private readonly Dictionary<string, List<ChatMessage>> mixed = [];
    private IReadOnlyList<CustomTab> tabs = [];
    private readonly Dictionary<string, int> versions = [];
    private readonly List<ChatMessage> home = [];
    private readonly List<(string Name, string World)> people = [];
    public Func<ChatMessage, bool> Skips = _ => false;
    public Action<string> Talks = _ => { };
    public Dictionary<string, DateTime> Closed = [];

    public int Epoch { get; private set; }

    public int Total { get; private set; }

    public IReadOnlyList<(string Name, string World)> People => people;

    public (string Name, string World)? LastTeller { get; private set; }

    public IEnumerable<string> Tells =>
        convs
            .Where(c => Convs.IsTell(c.Key) && c.Value.Count > 0 && !Closed.ContainsKey(c.Key))
            .OrderByDescending(c => c.Value[^1].Time)
            .Select(c => c.Key);

    public IEnumerable<string> Linkshells =>
        convs.Where(c => Convs.IsLinkshell(c.Key) && c.Value.Count > 0).Select(c => c.Key).Order(StringComparer.Ordinal);

    public int Version(string conv) => versions.GetValueOrDefault(conv);

    public IReadOnlyList<ChatMessage> Get(string conv) =>
        conv == Convs.Home ? home
        : mixed.TryGetValue(conv, out var t) ? t
        : convs.TryGetValue(conv, out var l) ? l
        : [];

    public int Unread(string conv)
    {
        var n = 0;
        foreach (var (k, v) in unread)
            if (Covers(conv, k.Conv, k.Source))
                n += v;
        return n;
    }

    public ChatMessage? MarkRead(params IEnumerable<string> views)
    {
        if (unread.Count == 0)
            return null;
        (ChatMessage Message, int Order)? first = null;
        foreach (var k in unread.Keys.Where(k => views.Any(v => Covers(v, k.Conv, k.Source))).ToList())
        {
            unread.Remove(k);
            if (firstUnread.Remove(k, out var f) && (first is null || f.Order < first.Value.Order))
                first = f;
        }

        return first?.Message;
    }

    public void MarkUnread(ChatMessage m)
    {
        var k = (m.Conv, m.Source);
        unread[k] = unread.GetValueOrDefault(k) + 1;
        firstUnread.TryAdd(k, (m, Total));
    }

    public bool Covers(string view, string conv, string source) =>
        view == conv || (Convs.IsTab(view) && tabs.FirstOrDefault(t => t.Id == view) is { } t && t.Has(source));

    public void SetTabs(IReadOnlyList<CustomTab> now)
    {
        tabs = now;
        mixed.Clear();
        foreach (var t in tabs)
        {
            mixed[t.Id] = convs.SelectMany(c => c.Value).Where(m => t.Has(m.Source)).OrderBy(m => m.Time).TakeLast(MaxPerConv).ToList();
            versions[t.Id] = Version(t.Id) + 1;
        }
    }

    public void Add(ChatMessage m)
    {
        if (m.Conv != Convs.Battle)
            Total++;
        if (Closed.TryGetValue(m.Conv, out var until) && (!m.Old || m.Time > until))
            Closed.Remove(m.Conv);
        if (!convs.TryGetValue(m.Conv, out var list))
            convs[m.Conv] = list = [];
        Push(list, m);
        versions[m.Conv] = Version(m.Conv) + 1;
        if (Convs.InHome(m.Conv))
        {
            Push(home, m);
            versions[Convs.Home] = Version(Convs.Home) + 1;
        }

        foreach (var tab in tabs)
        {
            if (!tab.Has(m.Source))
                continue;
            Push(mixed[tab.Id], m);
            versions[tab.Id] = Version(tab.Id) + 1;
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

    // Out of the list, with its messages kept, until someone writes in it or it is opened again.
    public void HideTell(string conv, DateTime now)
    {
        MarkRead(conv);
        Closed[conv] = now;
        if (Closed.Count > MostClosed)
            Closed.Remove(Closed.MinBy(c => c.Value).Key);
    }

    public void ShowTell(string conv) => Closed.Remove(conv);

    public void Close(string conv)
    {
        MarkRead(conv);
        convs.Remove(conv);
        versions[conv] = Version(conv) + 1;
    }

    public void Clear()
    {
        convs.Clear();
        unread.Clear();
        firstUnread.Clear();
        home.Clear();
        foreach (var t in mixed.Values)
            t.Clear();
        people.Clear();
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
            .TakeLast(max)
            .ToList();
    }

    public static List<ChatMessage> Search(IEnumerable<ChatMessage> among, string q, int max) =>
        among.Where(m => Matches(m, q)).TakeLast(max).ToList();

    private static bool Matches(ChatMessage m, string q) =>
        m.Text.Contains(q, StringComparison.OrdinalIgnoreCase) || m.Name.Contains(q, StringComparison.OrdinalIgnoreCase);

    public List<ChatMessage> Search(string q, int max, bool battle = false) =>
        convs
            .Where(c => c.Key == Convs.Battle == battle)
            .SelectMany(c => c.Value)
            .Where(m => Matches(m, q))
            .OrderBy(m => m.Time)
            .TakeLast(max)
            .ToList();
}
