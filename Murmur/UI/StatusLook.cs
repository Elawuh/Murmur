using System.Numerics;
using Murmur.Game;

namespace Murmur.UI;

// What someone is doing who is online, with the game's own icons.
public static class StatusLook
{
    public static string Called(Presence now) => now == Presence.Posing ? "In group pose" : now.ToString();

    public static uint Colour(Presence now, Theme t) =>
        now switch
        {
            Presence.Away => t.Away,
            Presence.Busy => t.Busy,
            Presence.Posing => t.Posing,
            _ => ChatWindow.OnlineDot,
        };

    // Of those picked in the settings. 0 is for nothing to show.
    public static uint Of(Presence now, ulong states, List<uint> shown) =>
        now switch
        {
            Presence.Unknown or Presence.Offline => 0,
            Presence.Away => Statuses.First(states | Statuses.Bit(Statuses.Away), shown),
            Presence.Busy => Statuses.First(states | Statuses.Bit(Statuses.Busy), shown),
            Presence.Posing => Statuses.First(states | Statuses.Bit(Statuses.Posing), shown),
            _ => Statuses.First(states, shown),
        };

    public static string Called(uint status) =>
        status switch
        {
            0 => "",
            Statuses.Away => Called(Presence.Away),
            Statuses.Busy => Called(Presence.Busy),
            Statuses.Posing => Called(Presence.Posing),
            _ => Statuses.Name(status),
        };

    public static void Draw(EmojiRenderer art, uint status, Vector2 centre, float size, float alpha)
    {
        if (art.GameIcon(Statuses.Icon(status), size) is not { } tex)
            return;
        var from = UI.Draw.Round(centre - new Vector2(size / 2));
        UI.Draw.List.AddImage(tex.Handle, from, from + new Vector2(size), Vector2.Zero, Vector2.One, Theme.Alpha(0xFFFFFFFF, alpha));
    }
}
