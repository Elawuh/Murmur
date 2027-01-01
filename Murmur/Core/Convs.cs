using Dalamud.Game.Text;

namespace Murmur.Core;

public static class Convs
{
    public const string Home = "home",
        Mentions = "mentions",
        Near = "near",
        Party = "party",
        Company = "fc",
        Novice = "nn",
        Pvp = "pvp",
        Alerts = "alerts",
        Log = "log",
        Battle = "battle",
        // Messages picked by hand.
        Pinned = "pinned",
        // What was written to be among those.
        Note = "note",
        Hidden = "";

    // The lists from the side tabs.
    public const string Side = "side:",
        Looking = Side + "looking",
        Around = Side + "zone",
        Pairs = Side + "pairs",
        Online = Side + "online";

    public static bool IsSide(string id) => id.StartsWith(Side, StringComparison.Ordinal);

    public static string Tell(string name, string world) => $"tell:{name}@{world}";

    public static string Tell((string Name, string World) who) => Tell(who.Name, who.World);

    public static bool IsTell(string id) => id.StartsWith("tell:", StringComparison.Ordinal);

    public static bool IsTab(string id) => id.StartsWith("tab:", StringComparison.Ordinal);

    // Everything from the tabs in a folder.
    public const string Folder = "folder:";

    // The one that all tells can be in, and what stands for all of them.
    public const string Tells = "tells",
        AnyTell = "tell:@";

    public static bool IsFolder(string id) => id.StartsWith(Folder, StringComparison.Ordinal);

    // Shows more than one chat.
    public static bool IsMixed(string id) => id is Home or Mentions or Pinned || IsTab(id) || IsFolder(id);

    public static bool IsLinkshell(string id) =>
        id.Length == 3 && (id.StartsWith("ls", StringComparison.Ordinal) || id.StartsWith("cw", StringComparison.Ordinal));

    public static bool InHome(string id) => id is Near or Party or Company or Pvp || IsLinkshell(id);

    public static bool IsEvents(string id) => id is Alerts or Log or Battle;

    public static Target? ReplyTarget(string id)
    {
        if (IsTell(id))
        {
            var at = id.LastIndexOf('@');
            return new Target(Chan.Tell, 0, id[5..at], id[(at + 1)..]);
        }

        if (IsLinkshell(id))
            return new Target(id[0] == 'l' ? Chan.Linkshell : Chan.CrossLinkshell, id[2] - '0');
        return id switch
        {
            Near => Target.Say,
            Party => new Target(Chan.Party),
            Company => new Target(Chan.FreeCompany),
            Novice => new Target(Chan.Novice),
            Pvp => new Target(Chan.PvpTeam),
            _ => null,
        };
    }

    public static Target? ReplyTarget(string id, XivChatType type) =>
        type switch
        {
            XivChatType.Yell => new Target(Chan.Yell),
            XivChatType.Shout => new Target(Chan.Shout),
            XivChatType.Alliance => new Target(Chan.Alliance),
            _ => ReplyTarget(id),
        };

    public static bool IsEmote(XivChatType t) => t is XivChatType.StandardEmote or XivChatType.CustomEmote;

    public static bool IsTellType(XivChatType t) => t is XivChatType.TellIncoming or XivChatType.TellOutgoing or XivChatType.GmTell;

    // Conversation for a message type. Tells return Hidden here because they need the other player's name.
    public static string For(XivChatType type)
    {
        var n = (int)type;
        if (n is >= 16 and <= 23)
            return "ls" + (n - 15);
        if (n is >= 86 and <= 93)
            return "ls" + (n - 85);
        if (n == 37)
            return "cw1";
        if (n is >= 101 and <= 107)
            return "cw" + (n - 99);
        if (n is >= 41 and <= 49)
            return Battle;
        return type switch
        {
            XivChatType.None => Hidden,
            XivChatType.Say
            or XivChatType.Yell
            or XivChatType.Shout
            or XivChatType.CustomEmote
            or XivChatType.StandardEmote
            or XivChatType.GmSay
            or XivChatType.GmShout
            or XivChatType.GmYell => Near,
            XivChatType.Party or XivChatType.CrossParty or XivChatType.Alliance or XivChatType.GmParty => Party,
            XivChatType.FreeCompany or XivChatType.GmFreeCompany => Company,
            XivChatType.NoviceNetwork or XivChatType.NoviceNetworkSystem or XivChatType.GmNoviceNetwork => Novice,
            XivChatType.PvPTeam or XivChatType.PvpTeamAnnouncement or XivChatType.PvpTeamLoginLogout => Pvp,
            XivChatType.Debug
            or XivChatType.Urgent
            or XivChatType.Notice
            or XivChatType.Echo
            or XivChatType.Alarm
            or XivChatType.RandomNumber
            or XivChatType.FreeCompanyAnnouncement
            or XivChatType.FreeCompanyLoginLogout
            or XivChatType.RetainerSale
            or XivChatType.MessageBook => Alerts,
            _ => Log,
        };
    }
}
