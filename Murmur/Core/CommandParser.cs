using System.Text.RegularExpressions;

namespace Murmur.Core;

public static partial class CommandParser
{
    [GeneratedRegex(@"^/(\S+)\s(.*)$", RegexOptions.Singleline)]
    private static partial Regex Head();

    [GeneratedRegex(@"^([\p{L}'\-]+ [\p{L}'\-]+)@(\p{L}+)\s(.*)$", RegexOptions.Singleline)]
    private static partial Regex TellTo();

    [GeneratedRegex(@"^(l|ls|linkshell|cwl|cwls|cwlinkshell)([1-8])$")]
    private static partial Regex Shell();

    public static Result Parse(string text)
    {
        var m = Head().Match(text);
        if (!m.Success)
            return default;
        var cmd = m.Groups[1].Value.ToLowerInvariant();
        var rest = m.Groups[2].Value;

        if (cmd is "r" or "reply")
            return new(Kind.Reply, null, rest);
        if (cmd is "t" or "tell")
        {
            var t = TellTo().Match(rest);
            return t.Success
                ? new(Kind.Channel, new Target(Chan.Tell, 0, t.Groups[1].Value, t.Groups[2].Value), t.Groups[3].Value)
                : default;
        }

        var ls = Shell().Match(cmd);
        if (ls.Success)
            return new(Kind.Channel, new Target(cmd[0] == 'l' ? Chan.Linkshell : Chan.CrossLinkshell, ls.Groups[2].Value[0] - '0'), rest);

        Chan? c = cmd switch
        {
            "s" or "say" => Chan.Say,
            "y" or "yell" => Chan.Yell,
            "sh" or "shout" => Chan.Shout,
            "p" or "party" => Chan.Party,
            "a" or "alliance" => Chan.Alliance,
            "fc" or "freecompany" => Chan.FreeCompany,
            "b" or "beginner" or "n" or "novice" => Chan.Novice,
            "pt" or "pvpteam" => Chan.PvpTeam,
            "e" or "echo" => Chan.Echo,
            _ => null,
        };
        return c is { } chan ? new(Kind.Channel, new Target(chan), rest) : default;
    }

    public enum Kind
    {
        None,
        Channel,
        Reply,
    }

    public readonly record struct Result(Kind Kind, Target? Target, string Rest);
}
