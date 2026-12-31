using System.Text;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using Murmur.Core;

namespace Murmur.Text;

// Lays out a message in Hebrew or Arabic. What draws the text only knows left to right, so each line is put in the order
// it is seen in, with its colours and links around the same words as before.
public static class RightToLeft
{
    // What comes before it, such as the name, stays where it is.
    public const char Start = '\u2068';

    private static ReadOnlySpan<byte> StartBytes => [0xE2, 0x81, 0xA8];

    private static ReadOnlySpan<byte> NewLine => [0x02, 0x10, 0x01, 0x03];

    // A letter or a picture, with what was switched on there.
    private sealed record Piece(byte[] Bytes, char Letter, Bidi.Kind Kind, int Style, bool Break = false);

    private sealed record Switch(MacroCode Code, byte[] On, byte[] Off);

    // Only in what is written: the numbers of a colour can look like one of their letters.
    public static bool Any(ReadOnlySpan<byte> text)
    {
        if (!Bidi.Any(text))
            return false;
        foreach (var p in new ReadOnlySeStringSpan(text))
            if (p.Type == ReadOnlySePayloadType.Text && Bidi.Any(p.Body))
                return true;
        return false;
    }

    // Whether all of it should be on the right. Not with something in front of it.
    public static bool IsOnRight(ReadOnlySpan<byte> text) =>
        text.IndexOf(StartBytes) <= 0 && Bidi.RunsRight(Read(text, []).Select(p => p.Kind));

    // Width is how wide some of it is drawn, and gap how wide the space of a number of steps is.
    public static byte[] Lay(byte[] text, float room, Func<byte[], float> width, Func<float, string> gap)
    {
        var from = text.AsSpan().IndexOf(StartBytes);
        var front = from > 0 ? text[..from] : [];
        var styles = new List<List<Switch>>();
        var all = Read(from >= 0 ? text.AsSpan(from + StartBytes.Length) : text, styles);
        var right = Bidi.RunsRight(all.Select(p => p.Kind));
        var levels = Bidi.Levels(all.ConvertAll(p => p.Kind), all.ConvertAll(p => p.Letter), right);

        // Spaces at the end aren't measured.
        var before = front.Length > 0 ? width([.. front, (byte)'x']) - width([(byte)'x']) : 0;
        var lines = Lines(all, room, before, width);
        var wide = lines.ConvertAll(l => width(Bytes(l)));
        if (lines.Count > 0)
            wide[0] += before;
        var to = new MemoryStream();
        to.Write(front);
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
                to.Write(NewLine);
            if (right && wide.Max() - wide[i] is > 0 and var left)
                to.Write(Encoding.UTF8.GetBytes(gap(left)));
            var (at, count) = lines[i];
            var (order, style) = (Bidi.Order(levels.AsSpan(at, count)), -1);
            foreach (var n in order)
            {
                var p = all[at + n];
                if (p.Style != style)
                {
                    Turn(to, styles, style, false);
                    Turn(to, styles, style = p.Style, true);
                }

                if (levels[at + n] % 2 == 1 && p.Letter != '\0' && Bidi.Mirror(p.Letter) is var m && m != p.Letter)
                    to.Write(Encoding.UTF8.GetBytes(m.ToString()));
                else
                    to.Write(p.Bytes);
            }

            Turn(to, styles, style, false);
        }

        return to.ToArray();

        byte[] Bytes((int From, int Count) l) => [.. all.Skip(l.From).Take(l.Count).SelectMany(p => p.Bytes)];
    }

    private static void Turn(MemoryStream to, List<List<Switch>> styles, int which, bool on)
    {
        if (which < 0)
            return;
        foreach (var s in on ? styles[which] : styles[which].AsEnumerable().Reverse())
            to.Write(on ? s.On : s.Off);
    }

    // As many whole words on each line as fit.
    private static List<(int From, int Count)> Lines(List<Piece> all, float room, float before, Func<byte[], float> width)
    {
        var lines = new List<(int, int)>();
        var space = width([(byte)' ']);
        var (from, end, used) = (0, 0, before);
        for (var i = 0; i < all.Count; )
        {
            if (all[i].Break)
            {
                lines.Add((from, end - from));
                (from, end, used) = (++i, i, 0);
                continue;
            }

            if (all[i].Kind == Bidi.Kind.Space)
            {
                used += space;
                i++;
                continue;
            }

            var to = i;
            while (to < all.Count && all[to] is { Break: false, Kind: not Bidi.Kind.Space })
                to++;
            var word = width([.. all.Skip(i).Take(to - i).SelectMany(p => p.Bytes)]);
            if (used + word > room && (end > from || (lines.Count == 0 && before > 0)))
            {
                lines.Add((from, end - from));
                (from, end, used) = (i, i, 0);
            }

            if (used + word > room)
            {
                // Longer than a line by itself.
                for (; i < to; i++)
                {
                    var one = width(all[i].Bytes);
                    if (used + one > room && i > from)
                    {
                        lines.Add((from, i - from));
                        (from, used) = (i, 0);
                    }

                    used += one;
                }
            }
            else
                used += word;

            i = end = to;
        }

        if (end > from || lines.Count == 0)
            lines.Add((from, end - from));
        return lines;
    }

    private static List<Piece> Read(ReadOnlySpan<byte> text, List<List<Switch>> styles)
    {
        var all = new List<Piece>();
        var on = new List<Switch>();
        styles.Add([]);
        foreach (var p in new ReadOnlySeStringSpan(text))
        {
            if (p.Type == ReadOnlySePayloadType.Text)
            {
                Letters(all, p.Body, styles.Count - 1);
                continue;
            }

            var bytes = new Lumina.Text.SeStringBuilder().Append(p).ToArray();
            if (p.Type != ReadOnlySePayloadType.Macro)
                continue;
            if (p.MacroCode == MacroCode.NewLine)
                all.Add(new Piece([], '\0', Bidi.Kind.Space, styles.Count - 1, true));
            else if (EndOf(p) is not { } off)
                all.Add(new Piece(bytes, '\0', Bidi.Kind.Other, styles.Count - 1));
            else
            {
                var code = p.MacroCode;
                if (bytes.AsSpan().SequenceEqual(off))
                {
                    if (on.FindLastIndex(s => s.Code == code) is >= 0 and var last)
                        on.RemoveAt(last);
                }
                else
                    on.Add(new Switch(code, bytes, off));
                styles.Add([.. on]);
            }
        }

        return Joined(all);
    }

    // What ends it again, for the ones that go on until then.
    private static byte[]? EndOf(ReadOnlySePayloadSpan p)
    {
        switch (p.MacroCode)
        {
            case MacroCode.Color or MacroCode.EdgeColor or MacroCode.ShadowColor:
                return [0x02, (byte)p.MacroCode, 0x02, 0xEC, 0x03];
            case MacroCode.ColorType or MacroCode.EdgeColorType or MacroCode.Bold or MacroCode.Italic or MacroCode.Edge or MacroCode.Shadow:
                return [0x02, (byte)p.MacroCode, 0x02, 0x01, 0x03];
            case MacroCode.Link:
                return p.TryGetExpression(out var kind) && kind.TryGetUInt(out var k) && k == (uint)LinkMacroPayloadType.Terminator
                    ? new Lumina.Text.SeStringBuilder().Append(p).ToArray()
                    : new Lumina.Text.SeStringBuilder().PopLink().ToArray();
            default:
                return null;
        }
    }

    private static void Letters(List<Piece> all, ReadOnlySpan<byte> text, int style)
    {
        for (var i = 0; i < text.Length; )
        {
            var length = Emoji.Match(text[i..], out _);
            if (length > 0)
            {
                all.Add(new Piece(text.Slice(i, length).ToArray(), '\0', Bidi.Kind.Other, style));
                i += length;
                continue;
            }

            if (Rune.DecodeFromUtf8(text[i..], out var rune, out length) != System.Buffers.OperationStatus.Done)
            {
                i += Math.Max(1, length);
                continue;
            }

            var bytes = text.Slice(i, length).ToArray();
            i += length;
            if (rune.Value is '\n' or '\r')
            {
                if (rune.Value == '\n')
                    all.Add(new Piece([], '\0', Bidi.Kind.Space, style, true));
                continue;
            }

            var letter = rune.IsBmp ? (char)rune.Value : '\0';
            if (
                Rune.GetUnicodeCategory(rune) is System.Globalization.UnicodeCategory.NonSpacingMark
                && !Bidi.IsLeftOut(letter)
                && all.Count > 0
            )
                all[^1] = all[^1] with { Bytes = [.. all[^1].Bytes, .. bytes], Letter = '\0' };
            else
                all.Add(new Piece(bytes, letter, Bidi.KindOf(rune.Value), style));
        }
    }

    private static List<Piece> Joined(List<Piece> all)
    {
        all.RemoveAll(p => p.Letter != '\0' && Bidi.IsLeftOut(p.Letter) && !Bidi.IsHidden(p.Letter));
        var to = new List<Piece>(all.Count);
        for (var i = 0; i < all.Count; i++)
        {
            var p = all[i];
            if (p.Letter != '\0')
            {
                var c = Arabic.Shape(i > 0 ? all[i - 1].Letter : '\0', p.Letter, i + 1 < all.Count ? all[i + 1].Letter : '\0');
                if (c == '\0' || Bidi.IsHidden(c))
                    continue;
                if (c != p.Letter)
                    p = p with { Bytes = Encoding.UTF8.GetBytes(c.ToString()), Letter = c };
            }

            to.Add(p);
        }

        return to;
    }
}
