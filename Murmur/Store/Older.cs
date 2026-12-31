using Murmur.Core;

namespace Murmur.Store;

// Saved messages from before the ones that were loaded at login, read when someone asks for them.
public sealed class Older(MessageStore store, History history, Renames renames, Func<string> character, Func<string, CustomTab?> tab)
{
    public const int Page = 300;

    // A tell with fewer messages than this gets its older ones by itself.
    private const int Few = 30;

    private readonly Dictionary<string, Past> pasts = [];
    private CancellationTokenSource stop = new();
    private int epoch;

    private sealed class Past
    {
        public readonly List<ChatMessage> Messages = [];
        public ChatMessage? First;
        public DateTime From;
        public int Skip;
        public Task<(List<ChatMessage> Found, bool More)>? Reading;
        public bool Done;
        public int Version;
        public (int Past, int Store) Built = (-1, -1);
        public List<ChatMessage> All = [];
    }

    public int Version(string view) => pasts.TryGetValue(view, out var p) ? p.Version : 0;

    public bool Reading(string view) => pasts.TryGetValue(view, out var p) && p.Reading is not null;

    public bool Done(string view) => pasts.TryGetValue(view, out var p) && p.Done;

    public bool Can(string view) =>
        character().Length > 0
        && view != Convs.Battle
        && (IsMixed(view) || Convs.ReplyTarget(view) is not null || Convs.IsEvents(view))
        && !Done(view)
        && !(history.LoadedAll && store.Get(view).Count < MessageStore.MaxPerConv);

    public void Forget()
    {
        stop.Cancel();
        stop.Dispose();
        stop = new CancellationTokenSource();
        pasts.Clear();
    }

    // The messages of a view with everything older that was asked for in front.
    public IReadOnlyList<ChatMessage> With(string view)
    {
        if (epoch != store.Epoch)
        {
            epoch = store.Epoch;
            Forget();
        }

        var now = store.Get(view);
        if (!pasts.TryGetValue(view, out var p))
            return now;
        var first = now.Count > 0 ? now[0] : null;
        if (p.First is null)
            p.First = first;
        else if (!ReferenceEquals(p.First, first))
        {
            // The oldest ones were let go, which leaves a hole in between.
            pasts.Remove(view);
            return now;
        }

        if (p.Reading is { IsCompleted: true } done)
        {
            p.Reading = null;
            p.Version++;
            if (done.IsCompletedSuccessfully)
                Take(p, done.Result.Found, done.Result.More);
        }

        if (p.Messages.Count == 0)
            return now;
        var built = (p.Version, store.Version(view));
        if (built != p.Built)
        {
            p.Built = built;
            var from = IsMixed(view) ? Whole(now) : 0;
            p.All = [.. p.Messages, .. now.Skip(from)];
        }

        return p.All;
    }

    private void Take(Past p, List<ChatMessage> found, bool more)
    {
        p.Done = !more;
        if (found.Count == 0)
            return;
        foreach (var m in found)
        {
            m.Conv = renames.Conv(m.Conv);
            store.Wrote(m);
        }
        var from = found[0].Time;
        p.Skip = found.Count(m => m.Time == from) + (from == p.From ? p.Skip : 0);
        p.From = from;
        p.Messages.InsertRange(0, found);
    }

    // Quiet channels are loaded from further back than busy ones. Where they are shown together, everything from
    // before the first complete part is read again, or it would look as if nobody else had said anything.
    private int Whole(IReadOnlyList<ChatMessage> now)
    {
        var i = 0;
        while (i < now.Count && now[i].Old && now[i].Time < history.LoadedFrom)
            i++;
        return i;
    }

    private static DateTime Second(DateTime t) => new(t.Ticks - (t.Ticks % TimeSpan.TicksPerSecond), t.Kind);

    private bool IsMixed(string view) => view is Convs.Home or Convs.Mentions || tab(view) is not null || Convs.IsFolder(view);

    // Someone you haven't talked to for a while looks like a stranger otherwise.
    public void Opened(string view)
    {
        if (Convs.IsTell(view) && !pasts.ContainsKey(view) && store.Get(view).Count < Few)
            Ask(view);
    }

    public void Ask(string view)
    {
        if (!Can(view) || Reading(view))
            return;
        if (!pasts.TryGetValue(view, out var p))
        {
            var now = store.Get(view).Skip(IsMixed(view) ? Whole(store.Get(view)) : 0).ToList();
            p = pasts[view] = new Past
            {
                First = store.Get(view).FirstOrDefault(),
                From = Second(now.Count > 0 ? now[0].Time : DateTime.Now),
            };
            p.Skip = now.TakeWhile(m => Second(m.Time) == p.From).Count();
        }

        var (who, from, skip, token) = (character(), p.From, p.Skip, stop.Token);
        var (filter, wanted) = Of(view);
        p.Reading = Task.Run(() => history.Before(who, from, skip, filter, wanted, Page, token), token);
    }

    // What belongs in a view, for looking through the saved chat.
    public (Filter Filter, Func<ChatMessage, bool> Wanted) Of(string view)
    {
        var wanted = Convs.IsFolder(view) ? InAny(store.InFolder(view)) : Belongs(view);
        return (Filter(view), Wanted);

        bool Wanted(ChatMessage m)
        {
            store.Claim(m);
            return wanted(m);
        }
    }

    private Func<ChatMessage, bool> Belongs(string view) =>
        view == Convs.Home ? m => store.InHome(m.Kind) && !store.Apart(m.Conv)
        : view == Convs.Mentions ? MessageStore.IsMention
        : tab(view)?.From.ToHashSet() is { } sources ? m => Kind.Has(sources, m.Kind) && !store.Apart(m.Conv)
        : Convs.IsEvents(view) ? m => m.Own.Length == 0
        : _ => true;

    // Each of them takes only what is its own here, because they were all read at once.
    private Func<ChatMessage, bool> InAny(IReadOnlyList<string> views)
    {
        var all = views.Where(v => v != Convs.Battle).Select(v => (Filter: Filter(v), Belongs: Belongs(v))).ToList();
        return m => all.Exists(v => v.Filter.Has(m.Conv, m.Type) && v.Belongs(m));
    }

    private Filter Filter(string view)
    {
        if (Convs.IsFolder(view))
        {
            var all = store.InFolder(view).Where(v => v != Convs.Battle).Select(Filter).ToList();
            return new Filter { Kinds = (conv, type) => all.Exists(f => f.Has(conv, type)) };
        }

        if (view == Convs.Mentions)
            return new Filter { Mentions = true };
        if (view == Convs.AnyTell)
            return new Filter { Kinds = (conv, _) => Convs.IsTell(conv) };
        if ((view == Convs.Home ? store.HomeFrom : tab(view)?.From.ToHashSet()) is { } from)
            return new Filter { Kinds = (conv, type) => Kind.MayHave(from, conv, type) };
        return new Filter { Convs = Convs.IsTell(view) ? Names(view) : [view] };
    }

    private List<string> Names(string tell)
    {
        var t = Convs.ReplyTarget(tell)!;
        return [tell, .. renames.Before(Alts.Key(t.Name, t.World)).Select(k => Convs.Tell(Alts.Split(k)))];
    }
}
