namespace Murmur.Game;

public sealed class Neighbours
{
    public Func<IEnumerable<Person>> Read = Around;
    private DateTime at;
    private List<Person> all = [];
    private Dictionary<(string Name, string World), DateTime> since = [];

    public IReadOnlyList<Person> All => Fresh(0.4);

    public int Count => Fresh(1).Count;

    public IEnumerable<Person> Sorted(AroundSort by) =>
        by switch
        {
            AroundSort.Name => All.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
            AroundSort.Newest => All.OrderByDescending(p => since.GetValueOrDefault((p.Name, p.World))),
            _ => All,
        };

    private List<Person> Fresh(double seconds)
    {
        if (DateTime.UtcNow - at < TimeSpan.FromSeconds(seconds))
            return all;
        at = DateTime.UtcNow;
        try
        {
            all = Read().OrderBy(p => p.Distance).DistinctBy(p => (p.Name, p.World)).ToList();
            var before = since;
            since = [];
            foreach (var p in all)
                since[(p.Name, p.World)] = before.GetValueOrDefault((p.Name, p.World), at);
        }
        catch (Exception e)
        {
            Svc.Log.Debug(e, "Could not list the players around you");
            all = [];
        }

        return all;
    }

    private static IEnumerable<Person> Around()
    {
        if (Svc.ClientState.IsPvP || Svc.Objects.LocalPlayer is not { } me)
            return [];
        if (DateTime.Now > friendsUntil)
            (friends, friendsUntil) = (GameActions.LastingOfFriends(), DateTime.Now.AddSeconds(10));
        return Players
            .Here.Where(p => p.GameObjectId != me.GameObjectId && p.Name.TextValue.Length > 0)
            .Select(p => new Person(
                p.Name.TextValue,
                p.HomeWorld.ValueNullable?.Name.ExtractText() ?? "",
                System.Numerics.Vector3.Distance(p.Position, me.Position),
                Online.FromRow(p.OnlineStatus.RowId),
                Statuses.Bit(p.OnlineStatus.RowId) | friends.GetValueOrDefault((p.Name.TextValue, (ushort)p.HomeWorld.RowId))
            ));
    }

    private static Dictionary<(string Name, ushort Home), ulong> friends = [];
    private static DateTime friendsUntil;

    public readonly record struct Person(string Name, string World, float Distance, Presence Is = Presence.Online, ulong States = 0);
}
