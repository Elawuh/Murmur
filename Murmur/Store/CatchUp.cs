using Murmur.Core;

namespace Murmur.Store;

// What was said to you while you were away. Tells are kept together by person.
public sealed class CatchUp
{
    private const int Most = 200;
    private static readonly TimeSpan Longest = TimeSpan.FromHours(1);

    public sealed record Row(ChatMessage First, ChatMessage Last, int Count);

    private readonly List<(ChatMessage Message, DateTime At)> recent = [];
    private readonly List<Row> rows = [];
    private DateTime? since;

    public IReadOnlyList<Row> Rows => rows;

    public void Add(ChatMessage m, DateTime now)
    {
        recent.RemoveAll(r => since is null && now - r.At > Longest);
        recent.Add((m, now));
        if (recent.Count > Most)
            recent.RemoveAt(0);
    }

    public void Answered(string conv)
    {
        recent.RemoveAll(r => r.Message.Conv == conv);
        rows.RemoveAll(r => r.Last.Conv == conv);
    }

    // The game only says you are away after a while, so it counts from when you were last seen.
    public void Update(bool away, Func<DateTime> seen)
    {
        if (away)
        {
            since ??= seen();
            return;
        }

        if (since is not { } from)
            return;
        since = null;
        var missed = recent.Where(r => r.At >= from).Select(r => r.Message).ToList();
        recent.Clear();
        var tells = missed
            .Where(m => Convs.IsTell(m.Conv))
            .GroupBy(m => m.Conv)
            .Select(g => new Row(g.First(), g.Last(), g.Count()))
            .ToList();
        rows.RemoveAll(r => tells.Exists(t => t.Last.Conv == r.Last.Conv));
        rows.InsertRange(0, tells.Concat(missed.Where(m => !Convs.IsTell(m.Conv)).Select(m => new Row(m, m, 1))));
    }

    public void Remove(Row row) => rows.Remove(row);

    public void Dismiss() => rows.Clear();

    public void Clear()
    {
        recent.Clear();
        rows.Clear();
        since = null;
    }
}
