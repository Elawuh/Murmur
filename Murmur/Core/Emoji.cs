using System.Buffers;
using System.Reflection;
using System.Text;

namespace Murmur.Core;

public sealed record EmojiEntry(string Name, string File, string Category, string Words);

// Emoji by :shortcode: and by character. Messages are sent with shortcodes, because the game drops real
// emoji from chat; anyone without the plugin sees the readable :name:.
public static class Emoji
{
    private const int MaxName = 40;

    private static readonly Dictionary<string, EmojiEntry> ByName = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, (EmojiEntry Entry, string File)> ByCode = new(StringComparer.Ordinal);

    public static IReadOnlyList<EmojiEntry> All { get; }

    static Emoji()
    {
        var list = new List<EmojiEntry>();
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Murmur.emoji.txt")!;
        using var r = new StreamReader(s);
        var category = "";
        while (r.ReadLine() is { } line)
        {
            if (line.StartsWith('#'))
            {
                category = line[1..].Trim();
                continue;
            }
            var part = line.Split('|');
            if (part.Length < 4)
                continue;
            var names = part[0].Split(',');
            var e = new EmojiEntry(names[0], part[1], category, part[0].Replace(',', ' ') + " " + part[2]);
            list.Add(e);
            foreach (var n in names)
                ByName.TryAdd(n, e);
            foreach (var file in part[3].Split(' ', StringSplitOptions.RemoveEmptyEntries).Prepend(e.File))
                ByCode.TryAdd(Bare(file), (e, file));
        }

        All = list;
    }

    public static bool TryGet(string name, out EmojiEntry e) => ByName.TryGetValue(name, out e!);

    public static int Match(ReadOnlySpan<byte> utf8, out string file)
    {
        file = "";
        if (utf8.IsEmpty)
            return 0;
        var b = utf8[0];
        if (b == (byte)':')
        {
            var len = MatchName(utf8, out var e);
            if (len > 0)
                file = e.File;
            return len;
        }

        if (b < 0xE2 && !(b is 0xC2 or (byte)'#' or (byte)'*' or (>= (byte)'0' and <= (byte)'9')))
            return 0;
        var n = MatchGlyph(utf8);
        if (n == 0 || !ByCode.TryGetValue(Code(utf8[..n]), out var hit))
            return 0;
        file = hit.File;
        return n;
    }

    public static string ToShortcodes(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var sb = new StringBuilder(text.Length);
        var from = 0;
        for (var i = 0; i < bytes.Length; )
        {
            var n = bytes[i] == ':' ? 0 : MatchGlyph(bytes.AsSpan(i));
            if (n == 0)
            {
                i++;
                continue;
            }
            sb.Append(Encoding.UTF8.GetString(bytes, from, i - from));
            if (ByCode.TryGetValue(Code(bytes.AsSpan(i, n)), out var hit))
                sb.Append(':').Append(hit.Entry.Name).Append(':');
            i += n;
            from = i;
        }

        return from == 0 ? text : sb.Append(Encoding.UTF8.GetString(bytes, from, bytes.Length - from)).ToString();
    }

    public static bool Any(string text)
    {
        var b = Encoding.UTF8.GetBytes(text);
        for (var i = 0; i < b.Length; i++)
            if (Match(b.AsSpan(i), out _) > 0)
                return true;
        return false;
    }

    public static int Only(string text)
    {
        var b = Encoding.UTF8.GetBytes(text);
        var found = 0;
        for (var i = 0; i < b.Length; )
        {
            if (b[i] == (byte)' ')
            {
                i++;
                continue;
            }
            var n = Match(b.AsSpan(i), out _);
            if (n == 0)
                return 0;
            found++;
            i += n;
        }

        return found;
    }

    public static IEnumerable<string> Names(string text)
    {
        var b = Encoding.UTF8.GetBytes(ToShortcodes(text));
        var found = new HashSet<string>();
        for (var i = 0; i < b.Length; )
        {
            EmojiEntry? e = null;
            var n = b[i] == (byte)':' ? MatchName(b.AsSpan(i), out e) : 0;
            if (n > 0)
                found.Add(e!.Name);
            i += Math.Max(1, n);
        }

        return found;
    }

    public static IEnumerable<EmojiEntry> Search(string q) =>
        All.Where(e => e.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.Name.Length)
            .Concat(
                All.Where(e =>
                    !e.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase)
                    && (" " + e.Words.Replace('_', ' ')).Contains(" " + q.Replace('_', ' '), StringComparison.OrdinalIgnoreCase)
                )
            );

    private static string Bare(string file) => string.Join('-', file.Split('-').Where(p => p != "fe0f"));

    private static string Code(ReadOnlySpan<byte> utf8)
    {
        var sb = new StringBuilder();
        for (var i = 0; Next(utf8, i, out var r, out var n); i += n)
        {
            if (r == 0xFE0F)
                continue;
            if (sb.Length > 0)
                sb.Append('-');
            sb.Append(r.ToString("x"));
        }

        return sb.ToString();
    }

    private static int MatchName(ReadOnlySpan<byte> s, out EmojiEntry e)
    {
        e = null!;
        for (var i = 1; i < s.Length && i <= MaxName + 1; i++)
        {
            var c = s[i];
            if (c == (byte)':')
                return i > 1 && ByName.TryGetValue(Encoding.ASCII.GetString(s[1..i]), out e!) ? i + 1 : 0;
            if (!(c is (>= (byte)'a' and <= (byte)'z') or (>= (byte)'0' and <= (byte)'9') or (byte)'_' or (byte)'+' or (byte)'-'))
                return 0;
        }

        return 0;
    }

    private static int MatchGlyph(ReadOnlySpan<byte> s)
    {
        if (!Next(s, 0, out var r, out var n))
            return 0;
        var pos = n;

        // 1️⃣ keycaps: digit, optional variation selector, U+20E3.
        if (r < 0x80)
        {
            if (Next(s, pos, out var k, out var kn) && k == 0xFE0F)
            {
                pos += kn;
                if (!Next(s, pos, out k, out kn))
                    return 0;
            }
            return k == 0x20E3 ? pos + kn : 0;
        }

        // Flags are pairs of regional indicators.
        if (r is >= 0x1F1E6 and <= 0x1F1FF)
            return Next(s, pos, out var r2, out var n2) && r2 is >= 0x1F1E6 and <= 0x1F1FF ? pos + n2 : 0;

        var coloured = Next(s, pos, out var vs, out var vn) && vs == 0xFE0F;
        if (coloured)
            pos += vn;
        // Symbols such as ♥ and ★ are ordinary text unless followed by the emoji selector.
        if (!coloured && !IsEmojiByDefault(r))
            return 0;

        while (Next(s, pos, out var x, out var xn))
        {
            if (x is 0xFE0F or (>= 0x1F3FB and <= 0x1F3FF) or (>= 0xE0020 and <= 0xE007F))
            {
                pos += xn;
                continue;
            }
            if (x == 0x200D && Next(s, pos + xn, out var j, out var jn) && j >= 0x2190)
            {
                pos += xn + jn;
                continue;
            }
            break;
        }

        return pos;
    }

    private static bool IsEmojiByDefault(int r) =>
        r
            is (>= 0x1F000 and <= 0x1FAFF)
                or 0x231A
                or 0x231B
                or (>= 0x23E9 and <= 0x23EC)
                or 0x23F0
                or 0x23F3
                or 0x25FD
                or 0x25FE
                or 0x2614
                or 0x2615
                or (>= 0x2648 and <= 0x2653)
                or 0x267F
                or 0x2693
                or 0x26A1
                or 0x26AA
                or 0x26AB
                or 0x26BD
                or 0x26BE
                or 0x26C4
                or 0x26C5
                or 0x26CE
                or 0x26D4
                or 0x26EA
                or 0x26F2
                or 0x26F3
                or 0x26F5
                or 0x26FA
                or 0x26FD
                or 0x2705
                or 0x270A
                or 0x270B
                or 0x2728
                or 0x274C
                or 0x274E
                or (>= 0x2753 and <= 0x2755)
                or 0x2757
                or (>= 0x2795 and <= 0x2797)
                or 0x27B0
                or 0x27BF
                or 0x2B1B
                or 0x2B1C
                or 0x2B50
                or 0x2B55;

    private static bool Next(ReadOnlySpan<byte> s, int at, out int rune, out int len)
    {
        rune = 0;
        len = 0;
        if (at >= s.Length || Rune.DecodeFromUtf8(s[at..], out var r, out len) != OperationStatus.Done)
            return false;
        rune = r.Value;
        return true;
    }
}
