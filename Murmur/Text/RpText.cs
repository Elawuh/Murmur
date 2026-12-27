namespace Murmur.Text;

public static class RpText
{
    public static List<(string Text, Kind Kind)> Split(string text, State st)
    {
        var parts = new List<(string, Kind)>();
        var from = 0;
        void Cut(int to, Kind kind)
        {
            if (to > from)
                parts.Add((text[from..to], kind));
            from = to;
        }

        var i = 0;
        while (i < text.Length)
        {
            if (st.Open != Kind.None)
            {
                var end = text.IndexOf(st.Close, i, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + st.Close.Length;
                Cut(i, st.Open);
                if (end >= 0)
                    st.Open = Kind.None;
                continue;
            }

            // Only at the start of a word: 6" is a length and 5*3 is a sum.
            var starts = i == 0 || char.IsWhiteSpace(text[i - 1]) || "([-–—*,.!?…".Contains(text[i - 1]);
            var (kind, close) = text[i] switch
            {
                '(' when string.CompareOrdinal(text, i, "((", 0, 2) == 0 => (Kind.Ooc, "))"),
                '"' when starts => (Kind.Speech, "\""),
                '“' => (Kind.Speech, "”"),
                '*'
                    when starts
                        && i + 2 < text.Length
                        && !char.IsWhiteSpace(text[i + 1])
                        && text[i + 1] != '*'
                        && text.IndexOf('*', i + 2) > 0 => (Kind.Action, "*"),
                _ => (Kind.None, ""),
            };
            if (kind == Kind.None)
            {
                i++;
                continue;
            }
            Cut(i, Kind.None);
            (st.Open, st.Close) = (kind, close);
            i += kind == Kind.Ooc ? 2 : 1;
            if (i == text.Length)
                Cut(i, kind);
        }

        Cut(text.Length, Kind.None);
        return parts;
    }

    public enum Kind
    {
        None,
        Speech,
        Action,
        Ooc,
    }

    public sealed class State
    {
        public Kind Open;
        public string Close = "";
    }
}
