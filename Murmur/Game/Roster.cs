using Murmur.Core;

namespace Murmur.Game;

// Who is online of your friends, your free company and your linkshells. The game only knows once it asks, as its own windows
// do when they are opened. So that happens when you open the tab or press refresh, and one at a time.
public sealed class Roster(Plugin plugin)
{
    public const string Friends = "friends";

    public static TimeSpan Settles = TimeSpan.FromSeconds(1),
        GivesUp = TimeSpan.FromSeconds(6),
        Between = TimeSpan.FromSeconds(0.5),
        Pressed = TimeSpan.FromSeconds(10),
        Fresh = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Looks = TimeSpan.FromSeconds(0.1),
        Glances = TimeSpan.FromSeconds(1);

    public sealed record Member(string Name, string World, Presence Is, string Where, ulong States = 0);

    // Everyone has those who are online first.
    public sealed record Members(IReadOnlyList<Member> Online, IReadOnlyList<Member> Everyone)
    {
        public IReadOnlyList<Member> Of(bool offline) => offline ? Everyone : Online;
    }

    private readonly Dictionary<string, (Members Who, DateTime At)> known = [];
    private readonly HashSet<string> failed = [];
    private readonly List<string> todo = [];
    private (string Id, int Count, DateTime Since) now = ("", 0, default);
    private (List<string> All, DateTime At) groups = ([], default);
    private DateTime asked,
        next,
        glance,
        seen;
    private bool warned,
        coming,
        newer;
    private List<RosterList.Entry> friends = [];

    public Func<string, bool> Ready = RosterList.Ready;
    public Func<bool> FriendsOpen = RosterList.FriendsOpen;
    public Func<string, bool> Ask = RosterList.Ask;
    public Func<string, bool?> Complete = RosterList.Complete;
    public Func<string, List<RosterList.Entry>> Read = RosterList.Read;
    public Func<IEnumerable<string>> Find = () =>
        GameActions.CompanyName().Length > 0 ? [Convs.Company, .. GameActions.Linkshells()] : GameActions.Linkshells();

    public IReadOnlyList<string> Groups()
    {
        seen = DateTime.UtcNow;
        if (DateTime.UtcNow - groups.At <= TimeSpan.FromSeconds(2))
            return groups.All;
        List<string> all = [Friends, .. Find()];
        // The game has no free company or linkshells elsewhere. What was there before leaving still counts.
        if (Travels)
            all = [.. all.Union(groups.All).OrderBy(Order)];
        groups = (all, DateTime.UtcNow);
        return all;
    }

    private static string Order(string id) =>
        (
            id == Friends ? "0"
            : id == Convs.Company ? "1"
            : id[0] == 'l' ? "2"
            : "3"
        ) + id;

    private bool Travels => plugin.HomeWorld.Length > 0 && Travel.Here() is { Length: > 0 } here && here != plugin.HomeWorld;

    public static string Called(string id) => id == Friends ? "Friends" : UI.Names.Of(id);

    // What to say in place of names, or above those from before.
    public string Note(string id, bool offline) =>
        Failed(id) ? "Unable to retrieve"
        : Of(id) is not { } all ? "Looking…"
        : all.Of(offline).Count == 0 ? "Nobody online"
        : "";

    public Members? Of(string id) => known.TryGetValue(id, out var k) ? k.Who : null;

    public bool Waits(string id) => now.Id == id || todo.Contains(id);

    public bool Failed(string id) => failed.Contains(id) && !Waits(id);

    public void Want(string id, bool pressed = false)
    {
        if (Waits(id) || (known.TryGetValue(id, out var k) && DateTime.UtcNow - k.At < (pressed ? Pressed : Fresh)))
            return;
        todo.Add(id);
    }

    public void Want(IEnumerable<string> ids, bool pressed = false)
    {
        foreach (var id in ids)
            Want(id, pressed);
    }

    // Someone wants to see this one before the others.
    public void First(string id)
    {
        Want(id);
        if (todo.Remove(id))
            todo.Insert(0, id);
    }

    // For what can be seen, in case nothing is known of it yet.
    public void Need(string id)
    {
        if (Of(id) is null && !Failed(id))
            Want(id);
    }

    public string Number(string id) =>
        Of(id) is { } all ? all.Online.Count.ToString()
        : Failed(id) ? "–"
        : "";

    public void Update()
    {
        var time = DateTime.UtcNow;
        try
        {
            if (time >= glance && time - seen < Glances * 3)
            {
                glance = time + Glances;
                Glance();
            }
            if ((now.Id.Length == 0 && todo.Count == 0) || time < next)
                return;
            next = time + Looks;
            if (now.Id.Length > 0)
                Follow(time);
            else if (time - asked >= Between && Ready(todo[0]))
            {
                var id = todo[0];
                todo.RemoveAt(0);
                asked = time;
                (now, coming) = ((id, 0, time), false);
                if (Ask(id))
                {
                    coming = Complete(id) == false;
                    return;
                }
                failed.Add(id);
                now = ("", 0, default);
            }
        }
        catch (Exception e)
        {
            failed.UnionWith(todo.Append(now.Id).Where(id => id.Length > 0));
            todo.Clear();
            now = ("", 0, default);
            if (!warned)
                Svc.Log.Warning(e, "Could not see who is online. Further failures are not logged.");
            warned = true;
        }
    }

    // The game keeps one list of friends, and its own window asks for it too. That answer is as good as one of ours.
    private void Glance()
    {
        if (now.Id == Friends || !Svc.ClientState.IsLoggedIn || Svc.ClientState.IsPvP)
            return;
        if (Complete(Friends) != true)
        {
            newer = true;
            return;
        }
        var open = FriendsOpen();
        if (Of(Friends) is null && !open)
            return;
        var all = Read(Friends);
        if (all.Count == 0)
            return;
        if (newer || Of(Friends) is null || !all.SequenceEqual(friends))
            Keep(Friends, all);
        newer = false;
        if (open)
            todo.Remove(Friends);
    }

    // It comes a few at a time.
    private void Follow(DateTime time)
    {
        var (id, count, since) = now;
        // The game's own window took over, or this is between two areas.
        if (!Ready(id))
        {
            todo.Insert(0, id);
            now = ("", 0, default);
            return;
        }

        // Most lists say when all of it is there. Without that, it is once nothing more comes.
        if (coming)
        {
            if (Complete(id) != false)
                Keep(id, Read(id));
            else if (time - asked >= GivesUp)
                failed.Add(id);
            else
                return;
            now = ("", 0, default);
            return;
        }

        var all = Read(id);
        if (all.Count != count)
        {
            now = (id, all.Count, time);
            // Nothing is known yet, so the first of them are better than none.
            if (id == Convs.Company && Of(id) is null)
                Keep(id, all);
        }
        // The friends from before stay until the answer is there.
        else if (count > 0 && time - since >= (id == Friends ? Settles * 3 : Settles))
        {
            Keep(id, all);
            now = ("", 0, default);
        }
        else if (count == 0 && time - asked >= GivesUp)
        {
            failed.Add(id);
            now = ("", 0, default);
        }
    }

    private void Keep(string id, List<RosterList.Entry> all)
    {
        failed.Remove(id);
        if (id == Friends)
            friends = all;
        var everyone = all.Where(e => e.Name.Length > 0 && (e.Name, e.World) != (plugin.PlayerName, plugin.HomeWorld))
            .OrderBy(e => !IsOn(e.Is))
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(e => new Member(e.Name, e.World, e.Is, e.Where, e.States))
            .ToList();
        known[id] = (new Members([.. everyone.Where(m => IsOn(m.Is))], everyone), DateTime.UtcNow);

        static bool IsOn(Presence now) => now >= Presence.Online;
    }

    public void Clear()
    {
        known.Clear();
        failed.Clear();
        todo.Clear();
        (now, groups, asked) = (("", 0, default), ([], default), default);
        (friends, newer) = ([], false);
    }
}
