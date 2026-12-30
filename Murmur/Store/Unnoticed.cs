namespace Murmur.Store;

// Messages you may not have noticed, in chats that flash. One in an open tab is read right away, whether or not you were looking.
public sealed class Unnoticed
{
    private const double Least = 2;

    // Star is the kind of the last message from a favourite, if there is one.
    private readonly record struct Wait(DateTime At, string Kind, int Count, string? Star);

    private readonly Dictionary<string, Wait> waiting = [];
    private (Func<string, string, bool> Covers, DateTime At)? typed;

    public bool Has(string conv) => waiting.ContainsKey(conv);

    public int Count(string conv) => waiting.GetValueOrDefault(conv).Count;

    public bool Starred(string conv) => waiting.GetValueOrDefault(conv).Star is not null;

    public IEnumerable<(string Conv, string Kind)> Stars =>
        waiting.Where(w => w.Value.Star is not null).Select(w => (w.Key, w.Value.Star!));

    public void Add(ChatMessage m, DateTime now, bool favourite = false)
    {
        if (m.Mine)
            waiting.Remove(m.Conv);
        else if (!m.Quiet && !(typed is { } t && (now - t.At).TotalSeconds < 0.1 && t.Covers(m.Conv, m.Kind)))
        {
            var was = waiting.GetValueOrDefault(m.Conv);
            waiting[m.Conv] = new Wait(now, m.Kind, was.Count + 1, favourite ? m.Kind : was.Star);
        }
    }

    // Flashes like a message from a favourite, until you look at it.
    public void Remind(string conv, string kind, DateTime now) =>
        waiting[conv] = new Wait(now, kind, Math.Max(1, waiting.GetValueOrDefault(conv).Count), kind);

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
