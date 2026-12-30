using Dalamud.Game.Text;

namespace Murmur.Core;

public static class Sources
{
    public const string Say = "say",
        Yell = "yell",
        Shout = "shout",
        Emote = "emote",
        Alliance = "alliance",
        Tells = "tells";

    public static readonly string[] All =
    [
        Say,
        Yell,
        Shout,
        Emote,
        Convs.Party,
        Alliance,
        Convs.Company,
        .. Enumerable.Range(1, 8).Select(i => "ls" + i),
        .. Enumerable.Range(1, 8).Select(i => "cw" + i),
        Convs.Novice,
        Convs.Pvp,
        Tells,
        Convs.Alerts,
        Convs.Log,
        Convs.Battle,
    ];

    // What Home shows until you choose something else.
    public static readonly string[] AtFirst = [.. All.Where(s => Convs.InHome(Conv(s)))];

    public static IEnumerable<string> In(string conv) => All.Where(s => Conv(s) == conv);

    // Home used to go by whole channels.
    public static List<string> FromBefore(IReadOnlyCollection<string> without, bool tells) =>
        All.Where(s => s == Tells ? tells : AtFirst.Contains(s) && !without.Contains(Conv(s))).ToList();

    public static string Of(string conv, XivChatType type)
    {
        if (Convs.IsTell(conv))
            return Tells;
        if (conv == Convs.Near)
            return Convs.IsEmote(type) ? Emote
                : type is XivChatType.Yell or XivChatType.GmYell ? Yell
                : type is XivChatType.Shout or XivChatType.GmShout ? Shout
                : Say;
        return conv == Convs.Party && type == XivChatType.Alliance ? Alliance : conv;
    }

    public static string Conv(string source) =>
        source switch
        {
            Say or Yell or Shout or Emote => Convs.Near,
            Alliance => Convs.Party,
            Tells => Convs.AnyTell,
            _ => source,
        };

    public static Target? Target(string source) =>
        source switch
        {
            "" or Emote or Tells => null,
            Yell => new Target(Chan.Yell),
            Shout => new Target(Chan.Shout),
            Alliance => new Target(Chan.Alliance),
            _ => Convs.ReplyTarget(Conv(source)),
        };
}
