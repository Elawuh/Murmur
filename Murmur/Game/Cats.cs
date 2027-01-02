using System.Text.RegularExpressions;
using Murmur.Core;
using Murmur.Text;

namespace Murmur.Game;

// Once the cat has been by: /nyan and /meow in front of a message, or a setting to leave it on.
public sealed partial class Cats(Plugin plugin)
{
    [GeneratedRegex(@"^\s*/(nyan|meow)(?:\s+(.*))?$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Asked();

    // The rest of a long message has been turned already.
    public string Turn(string text, int alreadySent, CatMode left)
    {
        if (alreadySent > 0 || (left == CatMode.Off && !text.Contains('/')))
            return text;
        var (mode, body) = (left, text);
        if (Asks(text, out var asked, out var after))
            (mode, body) = (asked, after);
        if (mode == CatMode.Off)
            return text;
        if (body.Trim().Length == 0)
            return asked == CatMode.Off ? text
                : asked == CatMode.Nyan ? "Nya~"
                : "Meow~";

        var names = plugin
            .Store.People.Select(p => p.Item1)
            .Concat(Svc.Party.Select(p => p.Name.TextValue))
            .Append(plugin.PlayerName)
            .ToHashSet();
        var command = plugin.Outbox.MeansCommand(body);
        return string.Join(
            SoftWrap.Break,
            body.Split(SoftWrap.Break).Select(line => command ? AfterCommand(line, mode, names) : CatSpeak.Turn(line, mode, names))
        );
    }

    // A command someone has made, or one of another plugin, goes first.
    public bool Asks(string text, out CatMode mode, out string after)
    {
        (mode, after) = (CatMode.Off, "");
        if (Asked().Match(text) is not { Success: true } m)
            return false;
        var name = m.Groups[1].Value.ToLowerInvariant();
        if (plugin.Commands.Find("/" + name) is not null || Svc.Commands.Commands.ContainsKey("/" + name))
            return false;
        (mode, after) = (name == "nyan" ? CatMode.Nyan : CatMode.Meow, m.Groups[2].Value);
        return true;
    }

    // Only what is said in a channel, as in "/p hello".
    private static string AfterCommand(string line, CatMode mode, IReadOnlySet<string> names)
    {
        var (said, r) = ("", CommandParser.Parse(line.TrimStart()));
        if (r.Kind != CommandParser.Kind.None)
            said = r.Rest;
        else if (CommandParser.Split(line.TrimStart()) is ("t", var rest) && CommandParser.SignOf(rest) is { Length: > 0 } sign)
            said = rest.TrimStart()[sign.Length..];
        return said.Length == 0 ? line : line[..^said.Length] + CatSpeak.Turn(said, mode, names);
    }
}
