using Murmur.Core;
using Murmur.Text;

namespace Murmur.Game;

// The game only knows its own chat box. What a command leaves out is filled in from the one of Murmur.
public sealed unsafe partial class Outbox
{
    // Who <t> is, for a tell to them.
    public Func<string, Target?> PlayerFor = GameActions.PlayerFor;

    // The linkshells of this character, as in "ls1" and "cw2".
    public Func<IReadOnlyList<string>> Shells = () => [];

    private readonly Dictionary<Chan, int> lastShell = [];

    private void Remember(Target? t)
    {
        if (t is { Chan: Chan.Linkshell or Chan.CrossLinkshell })
            lastShell[t.Chan] = t.Index;
    }

    public string Addressed(string line, Target? t, out string? problem)
    {
        problem = null;
        var (command, rest) = CommandParser.Split(line);
        switch (command)
        {
            case "t" when CommandParser.SignOf(rest) is { Length: > 0 } sign:
                if (PlayerFor(sign) is { } who)
                    return $"/tell {who.Name}@{who.World}{rest.TrimStart()[sign.Length..]}";
                // Someone of the party can be too far away to be found here. The game knows them still.
                if (!char.IsAsciiDigit(sign[1]) && Placeholders.IsSomeone(sign))
                    problem = $"{sign} isn't a player right now.";
                return line;

            case "dice" when t is not null && rest.Trim().All(char.IsAsciiDigit) && DiceIn(t) is { } channel:
                return rest.Trim() is { Length: > 0 } limit ? $"/dice {channel} {limit}" : $"/dice {channel}";

            case "l":
                return Numbered(Chan.Linkshell, "/linkshell");
            case "cwl":
                return Numbered(Chan.CrossLinkshell, "/cwlinkshell");
            default:
                return line;
        }

        string Numbered(Chan kind, string name) => ShellFor(kind, t, rest.Trim().Length == 0) is > 0 and var n ? $"{name}{n}{rest}" : line;
    }

    // The game has no dice for the others.
    private static string? DiceIn(Target t) =>
        t.Chan switch
        {
            Chan.Party => "party",
            Chan.Alliance => "alliance",
            Chan.FreeCompany => "freecompany",
            Chan.PvpTeam => "pvpteam",
            Chan.Linkshell => $"linkshell{t.Index}",
            Chan.CrossLinkshell => $"cwlinkshell{t.Index}",
            _ => null,
        };

    // The one being written in, or the last one. A message only goes to one that is certain.
    private int ShellFor(Chan kind, Target? t, bool onlySwitches)
    {
        if (t?.Chan == kind)
            return t.Index;
        var mine = Shells()
            .Where(s => s.StartsWith(kind == Chan.Linkshell ? "ls" : "cw", StringComparison.Ordinal))
            .Select(s => s[2] - '0')
            .ToList();
        if (lastShell.TryGetValue(kind, out var last) && mine.Contains(last))
            return last;
        return mine.Count == 1 || (onlySwitches && mine.Count > 0) ? mine[0] : 0;
    }
}
