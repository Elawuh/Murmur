using System.Text.RegularExpressions;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.Text;

// What Babel writes about someone's message: "[Babel] [FC] Juno Farrow@Moogle: Hello". At is where the translation starts.
public sealed partial record Translation(string Channel, string Name, string World, int At)
{
    public const string Babel = "Babel";

    // Babel can leave out the channel and the world.
    [GeneratedRegex(
        @"^\s*\[babel\]\s*(?:\[(?<channel>[^\]]{1,12})\]\s*)?(?<name>[^@:\[\]]{2,40})(?:@(?<world>\w+))?: (?=\S)",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Start();

    public static Translation? Read(string text)
    {
        var m = Start().Match(text);
        return m.Success ? new(m.Groups["channel"].Value, m.Groups["name"].Value, m.Groups["world"].Value, m.Length) : null;
    }

    // A macro comes as "[Babel] [FC] Juno Farrow@Moogle (macro):", with a line of its own for each of its lines.
    [GeneratedRegex(@"^(\s*\[babel\].*\S) \(macro\):\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Heading();

    // How it starts when it is one message.
    public static string? Macro(string text) =>
        Heading().Match(text) is { Success: true } m && m.Groups[1].Value + ": " is var start && Read(start + "x") is not null
            ? start
            : null;

    // Whether it can be of this message.
    public bool IsOf(ChatMessage m)
    {
        if (Convs.IsEvents(m.Conv) || m.Name.Length == 0 || m.Type == XivChatType.StandardEmote)
            return false;
        // In a sent tell it names the one it went to.
        if (m.Type == XivChatType.TellOutgoing)
            return Channel is "" or "Tell>" && Convs.ReplyTarget(m.Conv) is { } to && Is(to.Name, to.World);
        return Is(m.Name, m.World) && (Channel.Length == 0 || Channel == Short(m.Conv, m.Type));
    }

    private bool Is(string name, string world) => name == Name && (World.Length == 0 || world.Length == 0 || world == World);

    private static string Short(string conv, XivChatType type) =>
        type switch
        {
            XivChatType.Say => "Say",
            XivChatType.Yell => "Yell",
            XivChatType.Shout => "Shout",
            XivChatType.CustomEmote => "Emote",
            XivChatType.TellIncoming => "Tell",
            XivChatType.Alliance => "Alliance",
            _ => conv switch
            {
                Convs.Party => "Party",
                Convs.Company => "FC",
                Convs.Novice => "NN",
                Convs.Pvp => "PvP",
                _ when conv.StartsWith("cw", StringComparison.Ordinal) => "CWLS" + conv[2..],
                _ when Convs.IsLinkshell(conv) => "LS" + conv[2..],
                _ => "",
            },
        };

    // Babel can put what was said behind it, without the game's own symbols.
    public static bool Repeats(string text, ChatMessage of) => text.EndsWith(Behind(of), StringComparison.Ordinal);

    private static string Behind(ChatMessage of) => $" ({string.Concat(of.Text.Where(c => c is < '\uE000' or > '\uF8FF')).Trim()})";

    // Only the translation.
    public string Words(string text, ChatMessage? of) => Only(text, of).ReplaceLineEndings("\n");

    private string Only(string text, ChatMessage? of) =>
        of is not null && Repeats(text, of) && text.Length - Behind(of).Length > At ? text[At..^Behind(of).Length] : text[At..];
}
