using System.Text;
using Dalamud.Interface;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using Murmur.Text;
using Murmur.UI;

namespace Murmur.Web;

// A piece of a line that looks the same all through: text, or one picture. The page puts them next to each other.
// Text with its colour, an emoji by its file, a web link, an icon of the game by number, a mark by its name, a plugin
// by its place among the known ones. Named is for the name of whoever wrote it.
public sealed record Run(
    string? Text = null,
    string? Ink = null,
    string? Emoji = null,
    string? Url = null,
    uint? Icon = null,
    string? Mark = null,
    int? Plugin = null,
    bool? Named = null
)
{
    // From what the game window would draw. Light picks the game's text colours for light windows.
    public static List<Run> Read(ReadOnlySpan<byte> bytes, IReadOnlyList<string> urls, Func<uint, uint> gameColour)
    {
        var runs = new List<Run>();
        var colours = new Stack<string>();
        var text = new StringBuilder();
        var (link, url, named) = (false, (string?)null, false);

        void Cut()
        {
            if (text.Length == 0)
                return;
            runs.Add(new Run(text.ToString(), colours.TryPeek(out var c) ? c : null, Url: url, Named: named ? true : null));
            text.Clear();
        }

        void Picture(Run one)
        {
            Cut();
            runs.Add(one);
        }

        foreach (var p in new ReadOnlySeStringSpan(bytes))
        {
            if (p.Type == ReadOnlySePayloadType.Text)
            {
                Words(p.Body, text, Picture);
                continue;
            }

            if (p.Type != ReadOnlySePayloadType.Macro)
                continue;
            switch (p.MacroCode)
            {
                case MacroCode.NewLine:
                    text.Append('\n');
                    break;
                case MacroCode.NonBreakingSpace:
                    text.Append('\u00A0');
                    break;
                case MacroCode.Hyphen:
                    text.Append('-');
                    break;
                case MacroCode.Color:
                    Cut();
                    if (p.TryGetExpression(out var e) && e.TryGetUInt(out var bgra))
                        colours.Push($"#{bgra & 0xFFFFFF:x6}");
                    else
                        colours.TryPop(out _);
                    break;
                case MacroCode.ColorType:
                    Cut();
                    if (p.TryGetExpression(out var row) && row.TryGetUInt(out var id) && id != 0)
                        colours.Push($"#{gameColour(id) >> 8:x6}");
                    else
                        colours.TryPop(out _);
                    break;
                case MacroCode.Icon or MacroCode.Icon2 when p.TryGetExpression(out var i) && i.TryGetUInt(out var icon):
                    Picture(new Run(Icon: icon));
                    break;
                case MacroCode.Link when p.TryGetExpression(out var kind, out var first) && kind.TryGetUInt(out var k):
                    Cut();
                    link = k != (uint)LinkMacroPayloadType.Terminator;
                    named = link && k == (uint)MessageText.SenderLink;
                    url =
                        link && k == (uint)MessageText.UrlLink && first.TryGetUInt(out var n) && n < urls.Count && IsSafe(urls[(int)n])
                            ? urls[(int)n]
                            : null;
                    break;
                case MacroCode.Link:
                    Cut();
                    (link, named, url) = (false, false, null);
                    break;
            }
        }

        Cut();
        return runs;
    }

    private static bool IsSafe(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https";

    private static void Words(ReadOnlySpan<byte> utf8, StringBuilder text, Action<Run> picture)
    {
        for (var i = 0; i < utf8.Length; )
        {
            if (Core.Emoji.Match(utf8[i..], out var file) is > 0 and var length)
            {
                picture(new Run(Emoji: file));
                i += length;
                continue;
            }

            Rune.DecodeFromUtf8(utf8[i..], out var rune, out var used);
            i += Math.Max(1, used);
            if (rune.Value is >= EmojiRenderer.FirstPlugin and <= EmojiRenderer.LastPlugin)
                picture(new Run(Plugin: rune.Value - EmojiRenderer.FirstPlugin));
            else if (MarkOf(rune.Value) is { } mark)
                picture(new Run(Mark: mark));
            else if (rune.Value != RightToLeft.Start)
                text.Append(InWords(rune));
        }
    }

    private static string? MarkOf(int c) =>
        c == EmojiRenderer.FriendMark[0] ? "friend"
        : c == EmojiRenderer.CompanyMark[0] ? "company"
        : c == EmojiRenderer.WorldMark[0] ? "world"
        : c == EmojiRenderer.SyncMark[0] ? "player"
        : c == EmojiRenderer.LightlessMark[0] ? "lightless"
        : c == EmojiRenderer.BothSyncsMark[0] ? "both"
        : c == EmojiRenderer.TranslatedMark[0] ? "translated"
        : c == EmojiRenderer.SilentMark[0] ? "silent"
        : c is >= EmojiRenderer.FirstStatus and <= EmojiRenderer.LastStatus ? $"status{c - EmojiRenderer.FirstStatus}"
        : null;

    // The game's own symbols are only in the game's font.
    private static string InWords(Rune c) =>
        c.Value switch
        {
            0xE03C => "HQ",
            0xE03D => "Collectable",
            0xE040 => "【",
            0xE041 => "】",
            0xE05D => "✿",
            0xE0BB => "→ ",
            >= 0xE071 and <= 0xE08A => ((char)('A' + c.Value - 0xE071)).ToString(),
            >= 0xE090 and <= 0xE0AE => (c.Value - 0xE090 + 1).ToString(),
            >= 0xE000 and <= 0xF8FF => "▫",
            _ => c.ToString(),
        };

    public static string Letter(FontAwesomeIcon icon) => ((char)icon).ToString();
}
