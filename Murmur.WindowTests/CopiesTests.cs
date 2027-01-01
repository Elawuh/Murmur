using System.Numerics;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    // Group pose and posing plugins put copies next to people, under the same name.
    private void TestCopies()
    {
        static IPlayerCharacter Someone(ulong id, string name, float far) =>
            Fake.Of<IPlayerCharacter>(
                ("get_GameObjectId", _ => id),
                ("get_Name", _ => new Dalamud.Game.Text.SeStringHandling.SeString().Append(name)),
                ("get_Position", _ => new Vector3(far, 0, 0)),
                ("get_Address", _ => (nint)id)
            );
        var me = Someone(1, "Ivy Lockhart", 0);
        List<IPlayerCharacter> real = [me, Someone(2, "Sela Marsh", 4), Someone(3, "Hale Winter", 2)];
        List<IPlayerCharacter> all = [.. real, Someone(4, "Sela Marsh", 1), Someone(5, "Ivy Lockhart", 1)];
        var objects = typeof(Murmur.Svc).GetProperty("Objects")!;
        var was = objects.GetValue(null);
        objects.SetValue(
            null,
            Fake.Of<IObjectTable>(
                ("GetEnumerator", _ => all.Cast<Dalamud.Game.ClientState.Objects.Types.IGameObject>().GetEnumerator()),
                ("get_PlayerObjects", _ => real),
                ("get_LocalPlayer", _ => me)
            )
        );
        try
        {
            var near = string.Join(",", new Neighbours().All.Select(p => $"{p.Name} {p.Distance:0}"));
            Ok("around you: copies of people are left out", near == "Hale Winter 2,Sela Marsh 4", near);
            Ok("around you: a name is looked up as the one who is there", GameActions.Nearby("Sela Marsh", "")?.Address == 2);
            var twice = new Neighbours
            {
                Read = () => [new("Sela Marsh", "Kujata", 4), new("Sela Marsh", "Kujata", 1), new("Sela Marsh", "Ravana", 3)],
            };
            near = string.Join(",", twice.All.Select(p => $"{p.World} {p.Distance:0}"));
            Ok("around you: everyone once, and the same name from elsewhere too", near == "Kujata 1,Ravana 3" && twice.Count == 2, near);
        }
        finally
        {
            objects.SetValue(null, was);
        }
    }
}
