using Dalamud.Game.ClientState.Objects.SubKinds;

namespace Murmur.Game;

public static class Players
{
    // Group pose and posing plugins put copies of people next to them, with the same names. Those are kept apart from who
    // is really there, and this leaves them out.
    public static IEnumerable<IPlayerCharacter> Here => Svc.Objects.PlayerObjects.OfType<IPlayerCharacter>();
}
