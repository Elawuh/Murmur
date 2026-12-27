using System.Text;

namespace Murmur.Core;

public static class Splitter
{
    // The most the game accepts in one chat line, command included.
    public const int Limit = 500;

    public const int SuffixRoom = 10;

    public static List<string> Split(string text, int budget, Func<string, int> measure, int alreadySent = 0)
    {
        text = text.Trim();
        if (text.Contains(SoftWrap.Break))
        {
            var pieces = text.Split(SoftWrap.Break).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            return pieces.SelectMany(p => Split(p, budget, measure, pieces.Count > 1 ? Math.Max(1, alreadySent) : alreadySent)).ToList();
        }

        if (text.Length == 0)
            return [];
        if (alreadySent == 0 && measure(text) <= budget)
            return [text];

        var room = Math.Max(40, budget - SuffixRoom);
        var parts = new List<string>();
        var cur = new StringBuilder();
        foreach (var token in Tokens(text))
        {
            foreach (var piece in Fit(token, room, measure))
            {
                if (cur.Length > 0 && measure(cur + piece) > room)
                {
                    parts.Add(cur.ToString().Trim());
                    cur.Clear();
                }

                cur.Append(piece);
            }
        }

        if (cur.ToString().Trim() is { Length: > 0 } last)
            parts.Add(last);
        return parts;
    }

    public static string Number(string part, int index, int total) => total > 1 ? $"{part} ({index}/{total})" : part;

    private static IEnumerable<string> Tokens(string text)
    {
        var start = 0;
        var inPhrase = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '«')
                inPhrase = text.IndexOf('»', i) > 0;
            else if (text[i] == '»')
                inPhrase = false;
            if (!inPhrase && text[i] == ' ' && (i + 1 == text.Length || text[i + 1] != ' '))
            {
                yield return text[start..(i + 1)];
                start = i + 1;
            }
        }

        if (start < text.Length)
            yield return text[start..];
    }

    private static IEnumerable<string> Fit(string token, int room, Func<string, int> measure)
    {
        while (measure(token) > room)
        {
            var n = Math.Min(token.Length - 1, room);
            while (n > 1 && (measure(token[..n]) > room || char.IsLowSurrogate(token[n])))
                n--;
            yield return token[..n];
            token = token[n..];
        }

        yield return token;
    }
}
