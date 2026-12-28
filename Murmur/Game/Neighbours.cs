using Dalamud.Game.ClientState.Objects.SubKinds;

namespace Murmur.Game;

public sealed class Neighbours
{
    public Func<IEnumerable<Person>> Read = Around;
    private DateTime at;
    private List<Person> all = [];

    public IReadOnlyList<Person> All => Fresh(0.4);

    public int Count => Fresh(1).Count;

    private List<Person> Fresh(double seconds)
    {
        if (DateTime.UtcNow - at < TimeSpan.FromSeconds(seconds))
            return all;
        at = DateTime.UtcNow;
        try
        {
            all = Read().OrderBy(p => p.Distance).ToList();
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
        return Svc
            .Objects.OfType<IPlayerCharacter>()
            .Where(p => p.GameObjectId != me.GameObjectId && p.Name.TextValue.Length > 0)
            .Select(p => new Person(
                p.Name.TextValue,
                p.HomeWorld.ValueNullable?.Name.ExtractText() ?? "",
                System.Numerics.Vector3.Distance(p.Position, me.Position)
            ));
    }

    public readonly record struct Person(string Name, string World, float Distance);
}
