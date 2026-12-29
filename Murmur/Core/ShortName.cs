namespace Murmur.Core;

// In the order of the game's own setting, after the first.
public enum NameStyle
{
    Game,
    Full,
    Surname,
    Forename,
    Initials,
}

public enum Relation
{
    You,
    Party,
    Alliance,
    Friend,
    Company,
    Other,
}

public static class ShortName
{
    // Players have exactly two names. Anyone else keeps theirs.
    public static string Of(string name, NameStyle style)
    {
        if (style is NameStyle.Game or NameStyle.Full || name.Split(' ') is not [{ Length: > 0 } first, { Length: > 0 } last])
            return name;
        return style switch
        {
            NameStyle.Surname => $"{first} {last[0]}.",
            NameStyle.Forename => $"{first[0]}. {last}",
            _ => $"{first[0]}. {last[0]}.",
        };
    }
}
