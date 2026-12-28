using Murmur.Core;

namespace Murmur.Store;

public sealed class LogReader(History history) : IDisposable
{
    public const int Most = 5000;

    private CancellationTokenSource? stop;
    private Task<Result?>? work;

    public bool Busy => work is not null;

    public void Start(Query q)
    {
        stop?.Cancel();
        stop = new CancellationTokenSource();
        var token = stop.Token;
        work = Task.Run(() => Find(q, token));
    }

    public Result? Take()
    {
        if (work is not { IsCompleted: true })
            return null;
        var done = work.IsCompletedSuccessfully ? work.Result : null;
        work = null;
        return done ?? new Result([], [], [], false);
    }

    private Result? Find(Query q, CancellationToken token)
    {
        var channels = new HashSet<string>();
        var people = new HashSet<Person>();
        var days = new List<List<ChatMessage>>();
        var count = 0;
        foreach (var day in history.ReadDays(q.Character, q.Day, token))
        {
            foreach (var m in day)
            {
                channels.Add(m.Source);
                if (m.Mine)
                    people.Add(new Person("", "", true));
                else if (m.Name.Length > 0 && !Convs.IsEvents(m.Conv))
                    people.Add(new Person(m.Name, m.World));
            }

            var hits = day.Where(m => Matches(m, q)).ToList();
            days.Add(hits);
            if ((count += hits.Count) > Most)
                break;
        }

        if (token.IsCancellationRequested)
            return null;
        days.Reverse();
        return new Result(
            days.SelectMany(d => d).Skip(Math.Max(0, count - Most)).ToList(),
            Sources.All.Where(channels.Contains).ToList(),
            people.OrderBy(p => p.Me ? 0 : 1).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            count > Most
        );
    }

    public static bool Matches(ChatMessage m, Query q) =>
        (q.Channels.Count == 0 || q.Channels.Contains(m.Source))
        && (
            q.Who is not { } p
            || (p.Me ? m.Mine : (!m.Mine && m.Name == p.Name && m.World == p.World) || m.Conv == Convs.Tell(p.Name, p.World))
        )
        && (
            q.Words.Length == 0
            || m.Text.Contains(q.Words, StringComparison.OrdinalIgnoreCase)
            || m.Name.Contains(q.Words, StringComparison.OrdinalIgnoreCase)
        );

    public static string AsText(ChatMessage m, string channel)
    {
        var name = m.World.Length > 0 ? $"{m.Name}@{m.World}" : m.Name;
        var to = Convs.IsTell(m.Conv) && m.Mine ? $"to {m.Conv[(m.Conv.IndexOf(':') + 1)..]}, " : "";
        return $"[{m.Time:yyyy-MM-dd HH:mm}] [{channel}] {(m.HasSender ? $"{to}{name}: " : m.IsOwnEmote ? name + " " : "")}{m.Text.ReplaceLineEndings(" ")}";
    }

    public void Dispose()
    {
        stop?.Cancel();
        try
        {
            work?.Wait(1000);
        }
        catch (AggregateException) { }
    }

    public sealed record Person(string Name, string World, bool Me = false);

    public sealed record Query(string Character, DateTime? Day, string Words, IReadOnlySet<string> Channels, Person? Who);

    public sealed record Result(List<ChatMessage> Messages, List<string> Channels, List<Person> People, bool More);
}
