using Murmur.Core;

namespace Murmur.Store;

// All loaded messages plus unread counts. Main thread only.
public sealed class MessageStore
{
    public const int MaxPerConv = 2000;
    private const int MostClosed = 200;

    private readonly Dictionary<string, List<ChatMessage>> convs = [];
    private readonly Dictionary<(string Conv, string Source), int> unread = [];
    private readonly Dictionary<(string Conv, string Source), (ChatMessage Message, int Order)> firstUnread = [];
    private readonly Dictionary<string, List<ChatMessage>> mixed = [];
    private IReadOnlyList<CustomTab> tabs = [];
    private readonly Dictionary<string, int> versions = [];
    private readonly List<ChatMessage> home = [],
        mentions = [];
    private readonly List<ChatMessage> newMentions = [];
    private readonly List<(string Name, string World)> people = [];
    public Func<ChatMessage, bool> Skips = _ => false;
    public Action<string> Talks = _ => { };
    public Dictionary<string, DateTime> Closed = [];

    private int numbers;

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
        : conv == Convs.Mentions ? mentions
        : mixed.TryGetValue(conv, out var t) ? t
        : convs.TryGetValue(conv, out var l) ? l
        : [];

    // Channels that were taken out of Home. Never changed in place, because it is read in the background as well.
    public IReadOnlySet<string> HomeWithout { get; private set; } = new HashSet<string>();

    private bool homeTells;

    public bool InHome(string conv) => Convs.IsTell(conv) ? homeTells : Convs.InHome(conv) && !HomeWithout.Contains(conv);

    public void SetHome(IEnumerable<string> without, bool tells)
    {
        (HomeWithout, homeTells) = (without.ToHashSet(), tells);
        home.Clear();
        home.AddRange(InOrder(convs.Where(c => InHome(c.Key)).SelectMany(c => c.Value)).TakeLast(MaxPerConv));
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
            if (Covers(conv, k.Conv, k.Source))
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
            newMentions.RemoveAll(m => views.Any(v => Covers(v, m.Conv, m.Source)));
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
        if (IsMention(m))
            newMentions.Add(m);
    }

    public bool Covers(string view, string conv, string source) =>
        view == conv
        || (view == Convs.Home && InHome(conv))
        || (Convs.IsTab(view) && tabs.FirstOrDefault(t => t.Id == view) is { } t && t.Has(source));

    public void SetTabs(IReadOnlyList<CustomTab> now)
    {
        tabs = now;
        mixed.Clear();
        foreach (var t in tabs)
        {
            mixed[t.Id] = InOrder(convs.SelectMany(c => c.Value).Where(m => t.Has(m.Source))).TakeLast(MaxPerConv).ToList();
            versions[t.Id] = Version(t.Id) + 1;
        }
    }

    private static IEnumerable<ChatMessage> InOrder(IEnumerable<ChatMessage> all) => all.OrderBy(m => m.Time).ThenBy(m => m.Number);

    public void Add(ChatMessage m)
    {
        m.Number = ++numbers;
        if (m.Conv != Convs.Battle)
            Total++;
        if (Closed.TryGetValue(m.Conv, out var until) && (!m.Old || m.Time > until))
            Closed.Remove(m.Conv);
        if (!convs.TryGetValue(m.Conv, out var list))
            convs[m.Conv] = list = [];
        Push(list, m);
        versions[m.Conv] = Version(m.Conv) + 1;
        if (InHome(m.Conv))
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

    // A tell with someone who has another name now.
    public void Rename(string was, string now)
    {
        if (!convs.Remove(was, out var old))
            return;
        foreach (var m in old)
            m.Conv = now;
        convs[now] = InOrder(old.Concat(Get(now))).TakeLast(MaxPerConv).ToList();
        foreach (var k in unread.Keys.Where(k => k.Conv == was).ToList())
        {
            unread.Remove(k, out var n);
            unread[(now, k.Source)] = unread.GetValueOrDefault((now, k.Source)) + n;
            if (firstUnread.Remove(k, out var first))
                firstUnread.TryAdd((now, k.Source), first);
        }

        foreach (var c in new[] { was, now, Convs.Home }.Concat(tabs.Select(t => t.Id)))
            versions[c] = Version(c) + 1;
        var (from, to) = (Convs.ReplyTarget(was)!, Convs.ReplyTarget(now)!);
        if (people.Remove((from.Name, from.World)) && !people.Contains((to.Name, to.World)))
            people.Insert(0, (to.Name, to.World));
        if (LastTeller == (from.Name, from.World))
            LastTeller = (to.Name, to.World);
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
        unread.Clear();
        firstUnread.Clear();
        home.Clear();
        mentions.Clear();
        newMentions.Clear();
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
            .ThenBy(m => m.Number)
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
            .ThenBy(m => m.Number)
            .TakeLast(max)
            .ToList();
}
