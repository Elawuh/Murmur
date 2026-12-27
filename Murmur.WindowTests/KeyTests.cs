using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    private void TestKeys()
    {
        // As in game: Enter keeps its number, the slash has another.
        var state = Fake.Of<IKeyState>(
            ("GetValidVirtualKeys", _ => new[] { VirtualKey.RETURN, VirtualKey.OEM_2, VirtualKey.OEM_8 }),
            ("TryGetSeVirtualKey", a =>
            {
                a![1] = (VirtualKey)a[0]! switch
                {
                    VirtualKey.RETURN => 13,
                    VirtualKey.OEM_2 => 141,
                    _ => 0,
                };
                return (int)a[1]! != 0;
            })
        );
        var keys = KeyTakeover.FromGame(state);
        Ok("keys: Enter is Enter", keys.GetValueOrDefault(13) == VirtualKey.RETURN);
        Ok("keys: the slash is found by the game's number", keys.GetValueOrDefault(141) == VirtualKey.OEM_2);
        Ok("keys: one the game doesn't have is left out", keys.Count == 2, keys.Count);
    }
}
