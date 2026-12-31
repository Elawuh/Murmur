using System.Text;
using System.Text.RegularExpressions;
using Dalamud.Game.Text.SeStringHandling;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using Murmur.Core;
using SeStringBuilder = Lumina.Text.SeStringBuilder;

namespace Murmur.Text;

public static partial class MessageText
{
    public const LinkMacroPayloadType SenderLink = (LinkMacroPayloadType)0x60;
    public const LinkMacroPayloadType ChannelLink = (LinkMacroPayloadType)0x61;
    public const LinkMacroPayloadType UrlLink = (LinkMacroPayloadType)0x62;
    public const LinkMacroPayloadType PlaceLink = (LinkMacroPayloadType)0x63;
    public const LinkMacroPayloadType TargetLink = (LinkMacroPayloadType)0x64;
    public const LinkMacroPayloadType OthersLink = (LinkMacroPayloadType)0x65;
    public const LinkMacroPayloadType HaulLink = (LinkMacroPayloadType)0x66;
    public const LinkMacroPayloadType TranslatedLink = (LinkMacroPayloadType)0x67;
    public const LinkMacroPayloadType SilentLink = (LinkMacroPayloadType)0x68;
    public const uint CrossWorldIcon = 88;

    [GeneratedRegex(@"\b(?:https?://|www\.)[^\s<>""«»]+[^\s<>""«».,;:!?')\]]", RegexOptions.IgnoreCase)]
    private static partial Regex Url();

    // The player a name links to. Unlike Dalamud's own reader this works on any thread.
    public static (string Name, uint World)? Player(ReadOnlySpan<byte> sender)
    {
        foreach (var p in new ReadOnlySeStringSpan(sender))
            if (
                p.Type == ReadOnlySePayloadType.Macro
                && p.MacroCode == MacroCode.Link
                && p.TryGetExpression(out var kind, out _, out var at, out _, out var who)
                && kind.TryGetUInt(out var type)
                && type == (uint)LinkMacroPayloadType.Character
                && at.TryGetUInt(out var world)
                && who.TryGetString(out var name)
            )
                return (name.ExtractText(), world);
        return null;
    }

    // A name without the icons the game puts around it.
    public static string CleanName(string s) => new string(s.Where(c => char.IsLetter(c) || c is ' ' or '\'' or '-').ToArray()).Trim();

    public static byte[] Resolve(ReadOnlySpan<byte> raw, Func<ReadOnlySeString, ReadOnlySeString> evaluate)
    {
        var sb = new SeStringBuilder();
        foreach (var p in new ReadOnlySeStringSpan(raw))
        {
            if (p.Type != ReadOnlySePayloadType.Macro || p.MacroCode != MacroCode.Fixed)
            {
                sb.Append(p);
                continue;
            }

            var one = new SeStringBuilder().Append(p).ToReadOnlySeString();
            // The highest groups are links (player, item, map…), not phrases.
            var isLink = p.TryGetExpression(out var group, out _) && group.TryGetUInt(out var g) && g >= 199;
            var text = evaluate(one);
            if (isLink)
                sb.Append(text);
            else
                AppendPhrase(sb, text.ExtractText());
        }

        return sb.ToArray();
    }

    public static SeStringBuilder AppendPhrase(SeStringBuilder sb, string text) =>
        sb.AppendIcon((uint)BitmapFontIcon.AutoTranslateBegin).Append(text).AppendIcon((uint)BitmapFontIcon.AutoTranslateEnd);

    // The text of a real /dice result, or null. The game puts it between two icons that can't be typed,
    // so someone writing "Random! (1-61) 1" by hand isn't taken for one.
    public static string? Dice(ReadOnlySpan<byte> body, string startsWith)
    {
        StringBuilder? inside = null;
        foreach (var p in new ReadOnlySeStringSpan(body))
        {
            if (p.Type == ReadOnlySePayloadType.Text)
            {
                inside?.Append(Encoding.UTF8.GetString(p.Body));
                continue;
            }
            if (
                p.Type != ReadOnlySePayloadType.Macro
                || p.MacroCode != MacroCode.Icon
                || !p.TryGetExpression(out var e)
                || !e.TryGetUInt(out var icon)
            )
                continue;
            if (icon == (uint)BitmapFontIcon.AutoTranslateBegin)
                inside = new StringBuilder();
            else if (icon == (uint)BitmapFontIcon.AutoTranslateEnd && inside is not null)
            {
                var text = inside.ToString().Trim();
                if (startsWith.Length > 0 && text.StartsWith(startsWith, StringComparison.Ordinal))
                    return text;
                inside = null;
            }
        }

        return null;
    }

    public static uint Item(ReadOnlySpan<byte> s)
    {
        foreach (var p in new ReadOnlySeStringSpan(s))
            if (
                p.Type == ReadOnlySePayloadType.Macro
                && p.MacroCode == MacroCode.Link
                && p.TryGetExpression(out var kind, out var id)
                && kind.TryGetUInt(out var k)
                && k == (uint)LinkMacroPayloadType.Item
                && id.TryGetUInt(out var n)
            )
                return n >= 2000000 ? n : n % 500000;
        return 0;
    }

    public static string Plain(ReadOnlySpan<byte> s) => new ReadOnlySeStringSpan(s).ExtractText();

    public static void AppendBody(
        SeStringBuilder sb,
        ReadOnlySpan<byte> body,
        IReadOnlyList<string> words,
        Style style,
        List<string> urls,
        List<Place>? places = null
    )
    {
        var line = new Line(words, style, urls, places, style.Find is null ? "" : Plain(body));
        var rp = new RpText.State();
        var coloured = 0;
        var inLink = false;
        foreach (var p in new ReadOnlySeStringSpan(WholeLinks(body)))
        {
            if (p.Type == ReadOnlySePayloadType.Text)
            {
                if (inLink)
                    sb.Append(p);
                else
                {
                    var text = Encoding.UTF8.GetString(p.Body);
                    var plain = coloured > 0 ? line with { Words = [] } : line;
                    if (style.Rp is null || coloured > 0)
                    {
                        AppendText(sb, text, plain);
                        continue;
                    }
                    foreach (var (part, kind) in RpText.Split(text, rp))
                    {
                        var c = kind switch
                        {
                            RpText.Kind.Speech => style.Rp.Speech,
                            RpText.Kind.Action => style.Rp.Action,
                            RpText.Kind.Ooc => style.Rp.Ooc,
                            _ => 0u,
                        };
                        if (c != 0)
                            sb.PushColorRgba(c);
                        AppendText(sb, part, plain);
                        if (c != 0)
                            sb.PopColor();
                    }
                }

                continue;
            }

            if (p.Type == ReadOnlySePayloadType.Macro)
            {
                switch (p.MacroCode)
                {
                    case var code when IsColour(code):
                        coloured = Math.Max(0, coloured + (IsPop(p) ? -1 : 1));
                        break;
                    case MacroCode.Link:
                        inLink = !(p.TryGetExpression(out var e) && e.TryGetUInt(out var t) && t == (uint)LinkMacroPayloadType.Terminator);
                        break;
                }
            }

            sb.Append(p);
        }

        // A message cut off inside a link must not make the rest of the block clickable.
        if (inLink)
            sb.PopLink();
    }

    // Every colour in it goes through change. Both are 0xAABBGGRR. The game's own ones only have a number.
    public static byte[] Recolour(byte[] body, Func<uint, uint> change, Func<uint, uint> gameColour)
    {
        var sb = new SeStringBuilder();
        foreach (var p in new ReadOnlySeStringSpan(body))
        {
            if (p.Type != ReadOnlySePayloadType.Macro || !IsColour(p.MacroCode))
            {
                sb.Append(p);
                continue;
            }

            var edge = p.MacroCode is MacroCode.EdgeColor or MacroCode.EdgeColorType;
            if (IsPop(p))
            {
                _ = edge ? sb.PopEdgeColor() : sb.PopColor();
                continue;
            }

            p.TryGetExpression(out var e);
            e.TryGetUInt(out var c);
            // Written out, blue comes last.
            c = p.MacroCode is MacroCode.Color or MacroCode.EdgeColor
                ? (c & 0xFF00FF00) | ((c & 0xFF) << 16) | ((c >> 16) & 0xFF)
                : gameColour(c);
            _ = edge ? sb.PushEdgeColorRgba(change(c)) : sb.PushColorRgba(change(c));
        }

        return sb.ToArray();
    }

    private static bool IsColour(MacroCode code) =>
        code is MacroCode.Color or MacroCode.EdgeColor or MacroCode.ColorType or MacroCode.EdgeColorType;

    // A plugin that highlights a word inside a web address cuts the address into pieces. Its colours go after it.
    private static ReadOnlySpan<byte> WholeLinks(ReadOnlySpan<byte> body)
    {
        if (body.IndexOf("//"u8) < 0 && body.IndexOf("www"u8) < 0 && body.IndexOf("WWW"u8) < 0)
            return body;
        var sb = new SeStringBuilder();
        var text = new StringBuilder();
        var colours = new List<(int At, byte[] Raw)>();
        void Flush()
        {
            var whole = text.ToString();
            var links = colours.Count == 0 ? [] : Url().Matches(whole).ToList();
            var from = 0;
            foreach (var (at, raw) in colours)
            {
                var to = links.Find(m => m.Index < at && at < m.Index + m.Length) is { } m ? m.Index + m.Length : at;
                if (to > from)
                    sb.Append(whole[from..to]);
                sb.Append(new ReadOnlySeStringSpan(raw));
                from = to;
            }

            if (from < whole.Length)
                sb.Append(whole[from..]);
            text.Clear();
            colours.Clear();
        }

        foreach (var p in new ReadOnlySeStringSpan(body))
        {
            if (p.Type == ReadOnlySePayloadType.Text)
                text.Append(Encoding.UTF8.GetString(p.Body));
            else if (p.Type == ReadOnlySePayloadType.Macro && IsColour(p.MacroCode))
                colours.Add((text.Length, new SeStringBuilder().Append(p).ToArray()));
            else
            {
                Flush();
                sb.Append(p);
            }
        }

        Flush();
        return sb.ToArray();
    }

    // "Stop using this colour" is written as colour 0 (by number) or as the stack-pop expression.
    private static bool IsPop(in ReadOnlySePayloadSpan p)
    {
        if (!p.TryGetExpression(out var e))
            return true;
        return !e.TryGetUInt(out var v) || (v == 0 && p.MacroCode is (MacroCode.ColorType or MacroCode.EdgeColorType));
    }

    public static string PlainNames(ReadOnlySpan<byte> s)
    {
        var sb = new StringBuilder();
        foreach (var p in new ReadOnlySeStringSpan(s))
        {
            if (p.Type == ReadOnlySePayloadType.Text)
                sb.Append(Encoding.UTF8.GetString(p.Body));
            else if (IsWorldIcon(p))
                sb.Append('@');
        }

        return sb.ToString();
    }

    public static byte[] Hide(byte[] body, Mask mask, Mask.Kind kind)
    {
        var before = new HashSet<int>();
        var (n, text) = (0, -1);
        foreach (var p in new ReadOnlySeStringSpan(body))
        {
            if (p.Type == ReadOnlySePayloadType.Text)
                text = n;
            else if (IsWorldIcon(p) && text >= 0)
                before.Add(text);
            n++;
        }

        var sb = new SeStringBuilder();
        var (hidden, world, person) = (false, false, false);
        n = -1;
        foreach (var p in new ReadOnlySeStringSpan(body))
        {
            n++;
            if (p.Type == ReadOnlySePayloadType.Text)
            {
                var s = Encoding.UTF8.GetString(p.Body);
                if (world)
                {
                    var end = 0;
                    while (end < s.Length && char.IsLetter(s[end]))
                        end++;
                    s = s[end..];
                    world = false;
                }

                if (person && s.Trim().Split(' ') is { Length: 2 })
                    mask.Learn(s.Trim(), false);
                sb.Append(mask.Text(s, kind, before.Contains(n), out hidden));
                continue;
            }

            if (hidden && IsWorldIcon(p))
            {
                world = true;
                hidden = false;
                continue;
            }
            if (p.Type == ReadOnlySePayloadType.Macro && p.MacroCode == MacroCode.Link)
                person = p.TryGetExpression(out var e) && e.TryGetUInt(out var link) && link == (uint)LinkMacroPayloadType.Character;
            sb.Append(p);
        }

        return sb.ToArray();
    }

    public static bool IsWorldIcon(ReadOnlySePayloadSpan p) =>
        p.Type == ReadOnlySePayloadType.Macro
        && p.MacroCode == MacroCode.Icon
        && p.TryGetExpression(out var e)
        && e.TryGetUInt(out var icon)
        && icon == CrossWorldIcon;

    public static SeStringBuilder AppendNames(SeStringBuilder sb, string s)
    {
        var parts = s.Split('@');
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0)
                sb.AppendIcon(CrossWorldIcon);
            sb.Append(parts[i]);
        }

        return sb;
    }

    public static byte[] AddJobs(byte[] body, IReadOnlyList<(string Text, byte Job)> people)
    {
        var sb = new SeStringBuilder();
        foreach (var p in new ReadOnlySeStringSpan(body))
        {
            if (p.Type != ReadOnlySePayloadType.Text)
            {
                sb.Append(p);
                continue;
            }
            var text = Encoding.UTF8.GetString(p.Body);
            var from = 0;
            while (true)
            {
                var (at, who) = (-1, (Text: "", Job: (byte)0));
                foreach (var q in people)
                    if (JobNames.At(text, q.Text, from) is >= 0 and var i && (at < 0 || i < at))
                        (at, who) = (i, q);
                if (at < 0)
                    break;
                sb.Append(text[from..at]).AppendIcon(JobNames.Icon(who.Job)).Append(" " + who.Text);
                from = at + who.Text.Length;
            }

            sb.Append(text[from..]);
        }

        return sb.ToArray();
    }

    private static void AppendText(SeStringBuilder sb, string text, Line l)
    {
        var from = 0;
        foreach (Match m in Url().Matches(text))
        {
            AppendPlaces(sb, text[from..m.Index], l);
            l.Urls.Add(m.Value.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + m.Value : m.Value);
            sb.PushLink(UrlLink, (uint)l.Urls.Count - 1, 0, 0).PushColorRgba(l.Style.Link).Append(m.Value).PopColor().PopLink();
            from = m.Index + m.Length;
        }

        AppendPlaces(sb, text[from..], l);
    }

    private static void AppendPlaces(SeStringBuilder sb, string text, Line l)
    {
        var from = 0;
        if (l.Places is not null && l.Style.Find is not null)
            foreach (var f in l.Style.Find(text, l.Whole))
            {
                AppendWords(sb, text[from..f.At], l.Words, l.Style);
                l.Places.Add(f.Place);
                sb.PushLink(PlaceLink, (uint)l.Places.Count - 1, 0, 0)
                    .PushColorRgba(l.Style.Link)
                    .Append(text.Substring(f.At, f.Length))
                    .PopColor()
                    .PopLink();
                from = f.At + f.Length;
            }

        AppendWords(sb, text[from..], l.Words, l.Style);
    }

    private static void AppendWords(SeStringBuilder sb, string text, IReadOnlyList<string> words, Style style)
    {
        while (text.Length > 0)
        {
            var (at, len) = Find(text, words);
            if (at < 0)
            {
                sb.Append(text);
                return;
            }
            sb.Append(text[..at]).PushColorRgba(style.Accent).Append(text[at..(at + len)]).PopColor();
            text = text[(at + len)..];
        }
    }

    public static (int At, int Length) Find(string text, IReadOnlyList<string> words)
    {
        var best = (-1, 0);
        foreach (var w in words)
        {
            if (w.Length == 0)
                continue;
            for (
                var i = text.IndexOf(w, StringComparison.OrdinalIgnoreCase);
                i >= 0;
                i = i + 1 < text.Length ? text.IndexOf(w, i + 1, StringComparison.OrdinalIgnoreCase) : -1
            )
            {
                if (
                    (i > 0 && char.IsLetterOrDigit(text[i - 1])) || (i + w.Length < text.Length && char.IsLetterOrDigit(text[i + w.Length]))
                )
                    continue;
                if (best.Item1 < 0 || i < best.Item1)
                    best = (i, w.Length);
                break;
            }
        }

        return best;
    }

    public sealed record Style(uint Accent, uint Link, RpColours? Rp = null, Func<string, string, List<Places.Found>>? Find = null);

    public sealed record RpColours(uint Speech, uint Action, uint Ooc);

    private sealed record Line(IReadOnlyList<string> Words, Style Style, List<string> Urls, List<Place>? Places, string Whole);
}
