namespace Murmur.Store;

// Tells you may not have noticed. One in an open tab is read right away, whether or not you were looking.
public sealed class NewTells
{
    private const double Least = 2;
    private readonly Dictionary<string, (DateTime At, string Kind)> waiting = [];

    public bool Has(string conv) => waiting.ContainsKey(conv);

    public void Add(ChatMessage m, DateTime now)
    {
        if (m.Mine)
            waiting.Remove(m.Conv);
        else if (!m.Quiet)
            waiting[m.Conv] = (now, m.Kind);
    }

    public void Opened(string conv) => waiting.Remove(conv);

    // The mouse may just be resting there, so that only counts after a moment.
    public void Looking(Func<string, string, bool> covers, bool typing, DateTime now)
    {
        if (waiting.Count == 0)
            return;
        foreach (var (conv, w) in waiting.ToList())
            if ((typing || (now - w.At).TotalSeconds >= Least) && covers(conv, w.Kind))
                waiting.Remove(conv);
    }
}
