namespace Murmur.Store;

// Messages you may not have noticed, in chats that flash. One in an open tab is read right away, whether or not you were looking.
public sealed class Unnoticed
{
    private const double Least = 2;
    private readonly Dictionary<string, (DateTime At, string Kind, int Count)> waiting = [];
    private (Func<string, string, bool> Covers, DateTime At)? typed;

    public bool Has(string conv) => waiting.ContainsKey(conv);

    public int Count(string conv) => waiting.GetValueOrDefault(conv).Count;

    public void Add(ChatMessage m, DateTime now)
    {
        if (m.Mine)
            waiting.Remove(m.Conv);
        else if (!m.Quiet && !(typed is { } t && (now - t.At).TotalSeconds < 0.1 && t.Covers(m.Conv, m.Kind)))
            waiting[m.Conv] = (now, m.Kind, Count(m.Conv) + 1);
    }

    public void Opened(string conv) => waiting.Remove(conv);

    // The mouse may just be resting there, so that only counts after a moment.
    public void Looking(Func<string, string, bool> covers, bool typing, DateTime now)
    {
        if (typing)
            typed = (covers, now);
        if (waiting.Count == 0)
            return;
        foreach (var (conv, w) in waiting.ToList())
            if ((typing || (now - w.At).TotalSeconds >= Least) && covers(conv, w.Kind))
                waiting.Remove(conv);
    }
}
