using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Murmur.Core;

namespace Murmur.Store;

public sealed class LogReader(History history) : IDisposable
{
    public const int Most = 5000;

    // How often what was found so far is passed on.
    private const int Every = 300;

    private Search? now;

    private sealed class Search
    {
        public readonly CancellationTokenSource Stop = new();
        public Task<Result?>? Work;
        public Result? SoFar;
        public volatile float Done;
    }

    public bool Busy => now is not null;

    // How much of the days it has been through, up to 1.
    public float Done => now?.Done ?? 1;

    public void Start(Query q)
    {
        Stop();
        var search = now = new Search();
        search.Work = Task.Run(() => Find(q, search));
    }

    public void Stop()
    {
        now?.Stop.Cancel();
        now = null;
    }

    // The newest first: as long as it is busy there can be more.
    public Result? Take()
    {
        if (now is not { Work: { } work } search)
            return null;
        if (!work.IsCompleted)
            return Interlocked.Exchange(ref search.SoFar, null);
        now = null;
        if (work.Exception is { } e)
            history.Failed(e, "Could not search the chat history");
        return (work.IsCompletedSuccessfully ? work.Result : null) ?? new Result([], [], [], false);
    }

    private Result? Find(Query q, Search search)
    {
        var token = search.Stop.Token;
        var filter = (q.Within ?? new Filter()) with { When = q.When, Who = q.Who, Words = q.Words, Pattern = q.Pattern, Named = q.Named };
        if (q.Channels.Count > 0)
            filter = filter with { Kinds = (conv, type) => q.Channels.Contains(Sources.Of(conv, type)) };
        var index = q.When.OneDay is null && !q.Starred ? history.Index(q.Character, filter, q.Everyone, token) : new SearchIndex.Found();
        var days = new List<List<ChatMessage>>();
        var people = new List<Person>();
        var (count, passed, at) = (0, 0, Environment.TickCount64);
        if (q.Starred)
        {
            days.Add(history.Starred(q.Character, filter, q.Everyone ? Meet : null));
            count = days[0].Count;
            return Everything();
        }

        var all = history.Days(q.Character).Where(d => q.When.HasDay(d) && index.Days.GetValueOrDefault(d, true)).ToList();
        for (var i = 0; i < all.Count && count <= Most; i++)
        {
            if (token.IsCancellationRequested)
                return null;
            var day = all[i];
            // It is over once there are enough, however many days are left.
            search.Done = Math.Max(search.Done, Math.Max((float)i / all.Count, (float)count / Most));
            var hits = history.Read(q.Character, day, filter, !q.Everyone || index.Days.ContainsKey(day) ? null : Meet);
            if (q.Wanted is { } wanted)
                hits.RemoveAll(m => !wanted(m));
            if (hits.Count > 0)
                days.Add(hits);
            count += hits.Count;
            if (count == passed || Environment.TickCount64 - at < Every)
                continue;
            search.SoFar = Everything();
            (passed, at) = (count, Environment.TickCount64);
        }

        return Everything();

        Result Everything()
        {
            if (people.Count != index.People.Count + (index.Mine ? 1 : 0))
            {
                people = [.. index.People.Select(p => new Person(p.Name, p.World)).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
                if (index.Mine)
                    people.Insert(0, new Person("", "", true));
            }

            var channels = index.Kinds.Select(k => Sources.Of(k.Conv, k.Type)).ToHashSet();
            return new Result(
                [.. Enumerable.Reverse(days).SelectMany(d => d).Skip(Math.Max(0, count - Most))],
                [.. Sources.All.Where(channels.Contains)],
                people,
                count > Most
            );
        }

        void Meet(SavedLine l)
        {
            if (!q.When.HasTime(l.Time))
                return;
            index.Kinds.Add((l.Conv, l.Type));
            index.Mine |= l.Mine;
            if (!l.Mine && l.Name.Length > 0 && !Convs.IsEvents(l.Conv))
                index.People.Add((l.Name, l.World));
        }
    }

    // What was saved, and what is loaded in place of the same messages. Both have the oldest first.
    public static List<ChatMessage> Together(IReadOnlyList<ChatMessage> saved, IReadOnlyList<ChatMessage> loaded)
    {
        var had = new Dictionary<(long, string, string, string), int>();
        foreach (var m in loaded)
            CollectionsMarshal.GetValueRefOrAddDefault(had, Key(m), out _)++;
        var rest = saved.Where(m =>
        {
            ref var n = ref CollectionsMarshal.GetValueRefOrNullRef(had, Key(m));
            return Unsafe.IsNullRef(ref n) || n-- <= 0;
        });
        return [.. rest.Concat(loaded).OrderBy(m => Seconds(m.Time))];

        static long Seconds(DateTime t) => t.Ticks / TimeSpan.TicksPerSecond;
        static (long, string, string, string) Key(ChatMessage m) => (Seconds(m.Time), m.Name, m.World, m.Text);
    }

    public static string AsText(ChatMessage m, string channel, Func<string, string, string>? nickname = null)
    {
        var name = Called(m.Name, m.World);
        var to =
            !Convs.IsTell(m.Conv) || !m.Mine ? ""
            : nickname is not null && Convs.ReplyTarget(m.Conv) is { } who ? $"to {Called(who.Name, who.World)}, "
            : $"to {m.Conv[(m.Conv.IndexOf(':') + 1)..]}, ";
        var time = m.Time.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        return $"[{time}] [{channel}] {(m.HasSender ? $"{to}{name}: " : m.IsOwnEmote ? name + " " : "")}{m.Text.ReplaceLineEndings(" ")}";

        string Called(string name, string world)
        {
            var full = world.Length > 0 ? $"{name}@{world}" : name;
            return nickname?.Invoke(name, world) is { Length: > 0 } nick ? $"{nick} ({full})" : full;
        }
    }

    public void Dispose()
    {
        var work = now?.Work;
        Stop();
        try
        {
            work?.Wait(1000);
        }
        catch (AggregateException) { }
    }

    public sealed record Person(string Name, string World, bool Me = false);

    public sealed record Query(string Character, Period When, string Words, IReadOnlySet<string> Channels, Person? Who)
    {
        public Regex? Pattern { get; init; }
        public IReadOnlySet<(string Name, string World)>? Named { get; init; }
        public Filter? Within { get; init; }
        public Func<ChatMessage, bool>? Wanted { get; init; }

        // Only the ones with a star.
        public bool Starred { get; init; }

        // Whether to list every channel and player there is.
        public bool Everyone { get; init; } = true;
    }

    public sealed record Result(List<ChatMessage> Messages, List<string> Channels, List<Person> People, bool More);
}
