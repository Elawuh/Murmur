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

    // Of those picked in the settings.
    public static List<uint> Of(Presence now, ulong states, Configuration c)
    {
        if (now is Presence.Unknown or Presence.Offline)
            return [];
        var all = Statuses.In(
            (c.NoviceOnly ? states & ~Statuses.Lasting : states)
                | now switch
                {
                    Presence.Away => Statuses.Bit(Statuses.Away),
                    Presence.Busy => Statuses.Bit(Statuses.Busy),
                    Presence.Posing => Statuses.Bit(Statuses.Posing),
                    _ => 0,
                },
            c.ListIcons
        );
        return (c.SeveralInLists ? all : all.Take(1)).ToList();
    }

    public static string Called(List<uint> all) => string.Join("\n", all.Select(Called));

    public static string Called(uint status) =>
        status switch
        {
            0 => "",
            Statuses.Away => Called(Presence.Away),
            Statuses.Busy => Called(Presence.Busy),
            Statuses.Posing => Called(Presence.Posing),
            Statuses.InDuty => Statuses.Name(Statuses.Pvp),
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
