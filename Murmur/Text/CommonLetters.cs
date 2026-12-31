using System.Text;

namespace Murmur.Text;

// The letters most texts are written in, as ranges for ImGui. Windows' old encodings for each language begin with them.
public static class CommonLetters
{
    public static readonly Lazy<ushort[]> Korean = new(() => Of(949, 0xB0, 0xC8, 0xA1));
    public static readonly Lazy<ushort[]> Simplified = new(() => Of(936, 0xB0, 0xD7, 0xA1));
    public static readonly Lazy<ushort[]> Traditional = new(() => Of(950, 0xA4, 0xC6, 0x40));

    private static ushort[] Of(int page, int from, int to, int low)
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(
            page,
            EncoderFallback.ReplacementFallback,
            new DecoderReplacementFallback("")
        )!;
        var letters = new SortedSet<char>();
        for (var first = from; first <= to; first++)
        for (var second = low; second <= 0xFE; second++)
            letters.UnionWith(encoding.GetString([(byte)first, (byte)second]).Where(IsOne));
        return Ranges(letters);
    }

    // Chinese, or a Korean syllable or part of one.
    public static bool IsOne(char c) =>
        c is (>= '\u3400' and <= '\u4DBF') or (>= '\u4E00' and <= '\u9FFF') or (>= '\u3100' and <= '\u312F') || IsKorean(c);

    public static bool IsKorean(char c) =>
        c is (>= '\uAC00' and <= '\uD7A3') or (>= '\u1100' and <= '\u11FF') or (>= '\u3130' and <= '\u318F');

    public static ushort[] Ranges(IEnumerable<char> inOrder)
    {
        var ranges = new List<ushort>();
        foreach (var c in inOrder)
            if (ranges.Count > 0 && ranges[^1] == c - 1)
                ranges[^1] = c;
            else
                ranges.AddRange([c, c]);
        return [.. ranges, 0];
    }

    public static bool Has(ushort[] ranges, char c)
    {
        var (low, high) = (0, (ranges.Length / 2) - 1);
        while (low <= high)
        {
            var i = (low + high) / 2;
            if (c < ranges[i * 2])
                high = i - 1;
            else if (c > ranges[(i * 2) + 1])
                low = i + 1;
            else
                return true;
        }

        return false;
    }
}
