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

    // Away, busy and in group pose always, and the rest only when wanted. 0 is for nothing to show.
    public static uint Of(Presence now, uint status, bool rest) =>
        rest && now != Presence.Offline && Statuses.Tells(status)
            ? status
            : now switch
            {
                Presence.Away => Statuses.Away,
                Presence.Busy => Statuses.Busy,
                Presence.Posing => Statuses.Posing,
                _ => 0,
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
