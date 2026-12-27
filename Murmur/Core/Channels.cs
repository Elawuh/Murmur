namespace Murmur.Core;

public enum Chan
{
    Say,
    Yell,
    Shout,
    Party,
    Alliance,
    FreeCompany,
    Linkshell,
    CrossLinkshell,
    Novice,
    PvpTeam,
    Echo,
    Tell,
}

public sealed record Target(Chan Chan, int Index = 0, string Name = "", string World = "")
{
    public static readonly Target Say = new(Chan.Say);

    public string Prefix =>
        Chan switch
        {
            Chan.Say => "/say ",
            Chan.Yell => "/yell ",
            Chan.Shout => "/shout ",
            Chan.Party => "/party ",
            Chan.Alliance => "/alliance ",
            Chan.FreeCompany => "/freecompany ",
            Chan.Linkshell => $"/linkshell{Index} ",
            Chan.CrossLinkshell => $"/cwlinkshell{Index} ",
            Chan.Novice => "/beginner ",
            Chan.PvpTeam => "/pvpteam ",
            Chan.Echo => "/echo ",
            _ => World.Length > 0 ? $"/tell {Name}@{World} " : $"/tell {Name} ",
        };

    public string Label =>
        Chan switch
        {
            Chan.FreeCompany => "FC",
            Chan.Linkshell => $"LS{Index}",
            Chan.CrossLinkshell => $"CW{Index}",
            Chan.Novice => "Novice",
            Chan.PvpTeam => "PvP",
            Chan.Tell => Name.Split(' ')[0],
            _ => Chan.ToString(),
        };

    public string Conv =>
        Chan switch
        {
            Chan.Say or Chan.Yell or Chan.Shout => Convs.Near,
            Chan.Party or Chan.Alliance => Convs.Party,
            Chan.FreeCompany => Convs.Company,
            Chan.Linkshell => "ls" + Index,
            Chan.CrossLinkshell => "cw" + Index,
            Chan.Novice => Convs.Novice,
            Chan.PvpTeam => Convs.Pvp,
            Chan.Echo => Convs.Alerts,
            _ => Convs.Tell(Name, World),
        };
}
