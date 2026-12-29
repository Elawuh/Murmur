using System.Text;
using System.Text.RegularExpressions;

namespace Murmur.Core;

// A regular expression to search the chat with.
public static class Pattern
{
    // Null with the reason if it can't be used. This way of matching never gets stuck, whatever is typed, but it does without
    // look-arounds and back-references.
    public static Regex? Read(string text, out string problem)
    {
        problem = "";
        try
        {
            return new Regex(text, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        }
        catch (NotSupportedException)
        {
            problem = "Look-arounds and back-references can't be used here";
        }
        catch (ArgumentException)
        {
            problem = "This pattern isn't finished or has a mistake in it";
        }

        return null;
    }

    // Letters that are in everything it matches, so that the index can rule out days. Leaves out whatever isn't certain.
    public static List<string> Sure(string text)
    {
        var all = new List<string>();
        // Only one side of | has to be there, and what is in brackets can be optional.
        if (text.AsSpan().ContainsAny('|', '(', '#'))
            return all;
        var now = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '\\':
                    // What comes after some of these belongs to them, like the 41 of \x41.
                    if (i + 1 >= text.Length || !"dDwWsSbB.+*?^$[]{}/-".Contains(text[i + 1]))
                        return all;
                    i++;
                    End();
                    break;
                case '[':
                    End();
                    // The first one can be a ] that is looked for.
                    i = text.IndexOf(']', Math.Min(text.Length, i + (text.AsSpan(i).StartsWith("[^") ? 3 : 2)));
                    if (i < 0 || text.AsSpan(0, i).LastIndexOf('[') is var from && text.AsSpan(from, i - from).Contains('\\'))
                        return all;
                    break;
                case '*' or '?' or '{':
                    // The one before it doesn't have to be there.
                    if (now.Length > 0)
                        now.Length--;
                    End();
                    if (text[i] == '{')
                        i = text.IndexOf('}', i) is >= 0 and var close ? close : text.Length;
                    break;
                case var c when char.IsAsciiLetterOrDigit(c) || c == ' ':
                    now.Append(c);
                    break;
                default:
                    End();
                    break;
            }
        }

        End();
        return all;

        void End()
        {
            if (now.Length > 1)
                all.Add(now.ToString());
            now.Clear();
        }
    }
}
