using System.Globalization;
using System.Text;

namespace Murmur.Text;

// Hebrew and Arabic run from right to left, with numbers and other languages inside them the usual way round.
// Follows the Unicode rules for that, without the invisible characters that override them.
public static class Bidi
{
    public enum Kind : byte
    {
        Left,
        Right,
        ArabicLetter,
        Number,
        ArabicNumber,
        Plus,
        Unit,
        Separator,
        Space,
        Other,
    }

    public static bool Any(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
            if (c >= '\u0590' && IsRight(KindOf(c)))
                return true;
        return false;
    }

    // Their letters are D6 to DF, or EF AC to EF BB, in UTF-8.
    public static bool Any(ReadOnlySpan<byte> text)
    {
        for (var i = 0; i < text.Length; i++)
            if (text[i] is (>= 0xD6 and <= 0xDF) or 0xEF)
                return Any(Encoding.UTF8.GetString(text));
        return false;
    }

    public static bool IsRight(Kind k) => k is Kind.Right or Kind.ArabicLetter;

    public static bool IsHidden(char c) =>
        c is (>= '\u200C' and <= '\u200F') or '\u061C' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    // Hebrew vowel points.
    private static bool IsPoint(char c) =>
        c is (>= '\u0591' and <= '\u05BD') or '\u05BF' or '\u05C1' or '\u05C2' or '\u05C4' or '\u05C5' or '\u05C7';

    public static bool IsLeftOut(char c) => IsHidden(c) || IsPoint(c) || Arabic.IsSign(c);

    public static Kind KindOf(int c)
    {
        // The wide ones are like the usual ones.
        if (c is >= 0xFF01 and <= 0xFF5E)
            c -= 0xFEE0;
        switch (c)
        {
            case >= '0' and <= '9' or 0xB2 or 0xB3 or 0xB9 or >= 0x06F0 and <= 0x06F9 or >= 0x2070 and <= 0x2079 or >= 0x2080 and <= 0x2089:
                return Kind.Number;
            case >= 0x0660 and <= 0x0669 or 0x066B or 0x066C or 0x06DD or 0x0890 or 0x0891 or 0x08E2 or >= 0x0600 and <= 0x0605:
                return Kind.ArabicNumber;
            case '+' or '-' or 0x2212:
                return Kind.Plus;
            case '#'
            or '$'
            or '%'
            or >= 0xA2
            and <= 0xA5
            or 0xB0
            or 0xB1
            or 0x066A
            or 0x0609
            or 0x060A
            or >= 0x2030
            and <= 0x2034
            or >= 0x20A0
            and <= 0x20CF:
                return Kind.Unit;
            case ',' or '.' or '/' or ':' or 0xA0 or 0x060C or 0x202F or 0x2044:
                return Kind.Separator;
            case 0x0606
            or 0x0607
            or 0x060E
            or 0x060F
            or 0x06DE
            or 0x06E9
            or >= 0x07F6
            and <= 0x07F9
            or >= 0xFD3E
            and <= 0xFD4F
            or 0xFDCF
            or >= 0xFDFD
            and <= 0xFDFF:
                return Kind.Other;
            case 0xFB29:
                return Kind.Plus;
            case >= 0x0590 and <= 0x05FF or >= 0x07C0 and <= 0x085F or >= 0xFB1D and <= 0xFB4F:
                return Kind.Right;
            case >= 0x0600 and <= 0x07BF or >= 0x0860 and <= 0x08FF or >= 0xFB50 and <= 0xFDFF or >= 0xFE70 and <= 0xFEFC:
                return Kind.ArabicLetter;
        }

        if (c is >= 0xE000 and <= 0xF8FF || c > 0xFFFF)
            return Kind.Other;
        return char.GetUnicodeCategory((char)c) switch
        {
            UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.Control => Kind.Space,
            UnicodeCategory.UppercaseLetter
            or UnicodeCategory.LowercaseLetter
            or UnicodeCategory.TitlecaseLetter
            or UnicodeCategory.ModifierLetter
            or UnicodeCategory.OtherLetter
            or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.DecimalDigitNumber
            or UnicodeCategory.LetterNumber => Kind.Left,
            _ => Kind.Other,
        };
    }

    // The first letter decides which way all of it runs.
    public static bool RunsRight(IEnumerable<Kind> kinds) =>
        kinds.FirstOrDefault(k => k is Kind.Left or Kind.Right or Kind.ArabicLetter) is Kind.Right or Kind.ArabicLetter;

    // Even ones run to the right, odd ones to the left, higher ones are inside the others.
    public static byte[] Levels(IReadOnlyList<Kind> from, IReadOnlyList<char> letters, bool right)
    {
        var n = from.Count;
        var (all, k, way) = (new byte[n], from.ToArray(), right ? Kind.Right : Kind.Left);

        // Numbers belong to the letters before them.
        var strong = way;
        for (var i = 0; i < n; i++)
        {
            if (k[i] is Kind.Left or Kind.Right or Kind.ArabicLetter)
                strong = k[i];
            else if (k[i] == Kind.Number && strong == Kind.ArabicLetter)
                k[i] = Kind.ArabicNumber;
        }

        for (var i = 0; i < n; i++)
            if (k[i] == Kind.ArabicLetter)
                k[i] = Kind.Right;
        for (var i = 1; i < n - 1; i++)
            if (
                (k[i] == Kind.Plus && k[i - 1] == Kind.Number && k[i + 1] == Kind.Number)
                || (k[i] == Kind.Separator && k[i - 1] == k[i + 1] && k[i - 1] is Kind.Number or Kind.ArabicNumber)
            )
                k[i] = k[i - 1];
        for (var i = 0; i < n; )
        {
            var to = i;
            while (to < n && k[to] == Kind.Unit)
                to++;
            if (to == i)
            {
                i++;
                continue;
            }

            if ((i > 0 && k[i - 1] == Kind.Number) || (to < n && k[to] == Kind.Number))
                Array.Fill(k, Kind.Number, i, to - i);
            i = to;
        }

        strong = way;
        for (var i = 0; i < n; i++)
        {
            if (k[i] is Kind.Plus or Kind.Unit or Kind.Separator)
                k[i] = Kind.Other;
            else if (k[i] is Kind.Left or Kind.Right)
                strong = k[i];
            else if (k[i] == Kind.Number && strong == Kind.Left)
                k[i] = Kind.Left;
        }

        Brackets(k, letters, way);
        for (var i = 0; i < n; )
        {
            var to = i;
            while (to < n && k[to] is Kind.Space or Kind.Other)
                to++;
            if (to == i)
            {
                i++;
                continue;
            }

            var (before, after) = (i > 0 ? Side(k[i - 1]) : way, to < n ? Side(k[to]) : way);
            Array.Fill(k, before == after ? before : way, i, to - i);
            i = to;
        }

        for (var i = 0; i < n; i++)
            all[i] = (byte)(
                right
                    ? k[i] == Kind.Right
                        ? 1
                        : 2
                    : k[i] switch
                    {
                        Kind.Right => 1,
                        Kind.Left => 0,
                        _ => 2,
                    }
            );
        return all;
    }

    private static Kind Side(Kind k) => k is Kind.Number or Kind.ArabicNumber ? Kind.Right : k;

    // Both of a pair go the way of what is between them.
    private static void Brackets(Kind[] k, IReadOnlyList<char> letters, Kind way)
    {
        var open = new Stack<int>();
        var pairs = new List<(int From, int To)>();
        for (var i = 0; i < k.Length; i++)
        {
            if (k[i] != Kind.Other)
                continue;
            if (Opens.Contains(letters[i]))
                open.Push(i);
            else if (Closes.IndexOf(letters[i]) is >= 0 and var which && open.Any(o => letters[o] == Opens[which]))
            {
                while (letters[open.Peek()] != Opens[which])
                    open.Pop();
                pairs.Add((open.Pop(), i));
            }
        }

        foreach (var (from, to) in pairs.Order())
        {
            var (same, other) = (false, false);
            for (var i = from + 1; i < to; i++)
            {
                same |= Side(k[i]) == way;
                other |= Side(k[i]) is Kind.Left or Kind.Right && Side(k[i]) != way;
            }
            if (!same && !other)
                continue;
            var into = way;
            if (!same)
            {
                var before = way;
                for (var i = from - 1; i >= 0; i--)
                    if (Side(k[i]) is Kind.Left or Kind.Right)
                    {
                        before = Side(k[i]);
                        break;
                    }
                into = before;
            }

            (k[from], k[to]) = (into, into);
        }
    }

    private const string Opens = "([{\u2329\u27E8\u3008\u300C\u300E\u3010",
        Closes = ")]}\u232A\u27E9\u3009\u300D\u300F\u3011";
    private const string Mirrored = "()[]{}<>«»‹›≤≥\u27E8\u27E9\u3008\u3009\u300A\u300B\u300C\u300D\u300E\u300F\u3010\u3011";

    public static char Mirror(char c) => Mirrored.IndexOf(c) is >= 0 and var i ? Mirrored[i ^ 1] : c;

    // Which one to draw first, second and so on, for one line of it.
    public static int[] Order(ReadOnlySpan<byte> levels)
    {
        var order = Enumerable.Range(0, levels.Length).ToArray();
        byte most = 0;
        foreach (var l in levels)
            most = Math.Max(most, l);
        for (var at = most; at >= 1; at--)
        for (var i = 0; i < levels.Length; i++)
        {
            var from = i;
            while (i < levels.Length && levels[i] >= at)
                i++;
            if (i > from)
                Array.Reverse(order, from, i - from);
        }
        return order;
    }

    // For text in one line without anything else in it.
    public static string Show(string text)
    {
        if (!Any(text))
            return text;
        var shaped = Shaped(text);
        var kinds = shaped.Select(c => char.IsSurrogate(c) ? Kind.Other : KindOf(c)).ToList();
        var right = RunsRight(kinds);
        var levels = Levels(kinds, shaped.ToCharArray(), right);
        var to = new StringBuilder(shaped.Length);
        foreach (var i in Order(levels))
            to.Append(levels[i] % 2 == 1 ? Mirror(shaped[i]) : shaped[i]);
        // Pairs that make one character stay in order.
        for (var i = 0; i < to.Length - 1; i++)
            if (char.IsLowSurrogate(to[i]) && char.IsHighSurrogate(to[i + 1]))
                (to[i], to[i + 1]) = (to[i + 1], to[i]);
        return to.ToString();
    }

    // With the letters joined, still in the order they were written.
    public static string Shaped(string text)
    {
        var plain = string.Concat(text.Where(c => !IsPoint(c) && !Arabic.IsSign(c)));
        var to = new StringBuilder(plain.Length);
        for (var i = 0; i < plain.Length; i++)
        {
            var c = Arabic.Shape(i > 0 ? plain[i - 1] : '\0', plain[i], i + 1 < plain.Length ? plain[i + 1] : '\0');
            if (c != '\0' && !IsHidden(c))
                to.Append(c);
        }

        return to.ToString();
    }
}
