using Dalamud.Interface;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public static class Names
{
    public static Func<string, CustomTab?> Tab = _ => null;

    public static Func<string, TabFolder?> Folder = _ => null;

    public static Func<string, string> PluginName = id => id;

    public static Func<string, string> LinkshellName = GameActions.LinkshellName;

    public static Func<string> CompanyName = GameActions.CompanyName;

    // Whether a linkshell or the free company is shown by name there.
    public static Func<Target, bool> WantsOnButton = _ => true;
    public static Func<Target, bool> WantsInBox = _ => false;
    public static Func<bool> WantsOnTab = () => true;

    public static Func<string, string, string> Nickname = (_, _) => "";

    public static Func<bool> WithName = () => false;

    private const string Company = "Free Company";

    public static readonly Mask Mask = new();

    // As they are called here: their nickname when they have one.
    public static string Person(string name, string world) =>
        Mask.On ? Mask.Name(name)
        : Nickname(name, world) is { Length: > 0 } nickname ? Called(nickname, name)
        : name;

    public static string Called(string nickname, string name) => WithName() ? $"{nickname} ({name})" : nickname;

    public static string Label(Target t) =>
        t.Chan == Chan.Tell ? Short(t.Name, t.World)
        : OnButton(t) is { Length: > 0 } name ? name
        : t.Label;

    public static string OnButton(Target t) => WantsOnButton(t) ? Group(t) : "";

    // What a linkshell or the free company is called.
    private static string Group(Target t) =>
        Mask.On ? ""
        : t.Chan == Chan.FreeCompany ? CompanyName()
        : t.Chan is Chan.Linkshell or Chan.CrossLinkshell ? LinkshellName(t.Conv)
        : "";

    // Where there isn't much room.
    public static string Short(string name, string world) =>
        !Mask.On && Nickname(name, world) is { Length: > 0 } nickname ? nickname : Mask.FirstName(name);

    public static string Of(string conv) =>
        conv switch
        {
            _ when Convs.IsTab(conv) => Tab(conv)?.Name is { Length: > 0 } n ? n : "Unnamed tab",
            _ when Convs.IsFolder(conv) => Folder(conv)?.Name is { Length: > 0 } n ? n : "Folder",
            Convs.Home => "Home",
            Convs.Mentions => "Mentions",
            Convs.Near => "Nearby",
            Convs.Party => "Party",
            Convs.Company => WantsOnTab() && !Mask.On && CompanyName() is { Length: > 0 } company ? company : Company,
            Convs.Novice => "Novice Network",
            Convs.Pvp => "PvP Team",
            Convs.Alerts => "Alerts",
            Convs.Log => "Game log",
            Convs.Battle => "Battle",
            Convs.Pinned => "Pinned",
            Convs.Note => "Note",
            _ when Convs.IsSide(conv) => SideList.Title(conv),
            _ when Convs.IsTell(conv) && Convs.ReplyTarget(conv) is { } who => Person(who.Name, who.World),
            _ when Convs.IsLinkshell(conv) => Shell(conv),
            _ => conv,
        };

    // For tooltips: whoever has a nickname with their name.
    public static string Full(string conv) =>
        !Mask.On && Convs.IsTell(conv) && Convs.ReplyTarget(conv) is { } who && Nickname(who.Name, who.World) is { Length: > 0 } nickname
            ? $"{nickname} ({who.Name})"
            : Of(conv);

    private static string Shell(string conv)
    {
        var name = Mask.On ? "" : LinkshellName(conv);
        return name.Length > 0 ? name : (conv[0] == 'l' ? "Linkshell " : "Cross-world LS ") + conv[2];
    }

    public static string Tag(string conv, string otherwise)
    {
        var name = Convs.IsLinkshell(conv) && !Mask.On ? LinkshellName(conv) : "";
        return name.Length == 0 ? otherwise
            : name.Length > 16 ? name[..15].TrimEnd() + "…"
            : name;
    }

    public static string Source(string source) =>
        source switch
        {
            Sources.Say => "Say",
            Sources.Yell => "Yell",
            Sources.Shout => "Shout",
            Sources.Emote => "Emotes",
            Sources.Alliance => "Alliance",
            Sources.Tells => "Tells",
            _ when Kind.IsPlugin(source) => PluginName(source[Kind.FromPlugin.Length..]),
            _ => Of(source),
        };

    public static FontAwesomeIcon Icon(string conv) =>
        conv switch
        {
            _ when Convs.IsTab(conv) => (FontAwesomeIcon)(Tab(conv)?.Icon ?? 0xf005),
            _ when Convs.IsFolder(conv) => Folder(conv)?.Icon is { } own and not 0 ? (FontAwesomeIcon)own : FontAwesomeIcon.Folder,
            Convs.Home => FontAwesomeIcon.Home,
            Convs.Mentions => FontAwesomeIcon.At,
            Convs.Near => FontAwesomeIcon.CommentAlt,
            Convs.Party => FontAwesomeIcon.UserFriends,
            Convs.Company => FontAwesomeIcon.Flag,
            Convs.Novice => FontAwesomeIcon.Seedling,
            Convs.Pvp => FontAwesomeIcon.FistRaised,
            Convs.Alerts => FontAwesomeIcon.Bell,
            Convs.Log => FontAwesomeIcon.List,
            Convs.Battle => FontAwesomeIcon.Skull,
            Convs.Pinned => FontAwesomeIcon.Thumbtack,
            _ when Convs.IsSide(conv) => SideList.Icon(conv),
            _ => conv[0] == 'c' ? FontAwesomeIcon.Globe : FontAwesomeIcon.Link,
        };

    public static Target? ReplyTarget(string conv) => Convs.IsTab(conv) ? Tab(conv)?.Target : Convs.ReplyTarget(conv);

    public static string ColourOf(string conv) => Convs.IsTab(conv) ? Tab(conv)?.Target?.Conv ?? "" : conv;

    public static string Of(Target t) => t.Chan is Chan.Say or Chan.Yell or Chan.Shout or Chan.Alliance ? t.Chan.ToString() : Of(t.Conv);

    public static string Hint(Target t) =>
        t.Chan switch
        {
            Chan.Say => "Say something nearby",
            Chan.Yell => "Yell to the area",
            Chan.Shout => "Shout to the zone",
            Chan.Tell => "Message " + Short(t.Name, t.World),
            _ => "Message "
                + (
                    WantsInBox(t) && Group(t) is { Length: > 0 } name ? name
                    : Convs.IsLinkshell(t.Conv) ? t.Label
                    : t.Chan == Chan.FreeCompany ? Company
                    : Of(t)
                ),
        };
}
