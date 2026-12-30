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

    [GeneratedRegex(@"^/(\S+)(.*)$", RegexOptions.Singleline)]
    private static partial Regex First();

    [GeneratedRegex(@"^\s+(<[A-Za-z0-9]{1,10}>)(?=\s|$)")]
    private static partial Regex SignFirst();

    [GeneratedRegex(@"^\s+([\p{L}'\-]+ [\p{L}'\-]+)\s*$")]
    private static partial Regex NameOnly();

    // The game's commands for chat in its own language, with the English one for each.
    public static IReadOnlyDictionary<string, string> Local = new Dictionary<string, string>();

    // What a line starts with, always as the short English command, and the rest with the space before it.
    public static (string Command, string After) Split(string text)
    {
        var m = First().Match(text);
        if (!m.Success)
            return ("", text);
        var word = m.Groups[1].Value.ToLowerInvariant();
        word = Local.GetValueOrDefault(word, word) switch
        {
            "tell" => "t",
            "reply" => "r",
            "linkshell" => "l",
            "cwlinkshell" => "cwl",
            var other => other,
        };
        return (word, m.Groups[2].Value);
    }

    // The <t> that starts "<t> hello", or nothing.
    public static string SignOf(string rest) => SignFirst().Match(rest).Groups[1].Value;

    // The name in "/tell First Last" without a world or a message.
    public static string NameIn(string text) => Split(text) is ("t", var rest) ? NameOnly().Match(rest).Groups[1].Value : "";

    public static Result Parse(string text)
    {
        var m = Head().Match(text);
        if (!m.Success)
            return default;
        var cmd = Split(text).Command;
        var rest = m.Groups[2].Value;

        if (cmd == "r")
            return new(Kind.Reply, null, rest);
        if (cmd == "t")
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
