namespace Murmur.Core;

// Line breaks for the typing boxes, which can't wrap by themselves. A break that is only there to fit
// stands in for a space, so the text keeps its length and the cursor its place. Enter makes a real one,
// written as "¶ ", and starts a new message. In the small box that is Shift+Enter or Ctrl+Enter, unless one of them sends.
public static class SoftWrap
{
    public const char Break = '¶';

    public static string Flow(string raw, float width, Func<string, float> measure)
    {
        var a = raw.ToCharArray();
        var line = 0;
        var space = -1;
        for (var i = 0; i <= a.Length; i++)
        {
            if (i < a.Length && a[i] != ' ')
                continue;
            if (space >= line && measure(raw[line..i]) > width)
            {
                a[space] = '\n';
                line = space + 1;
            }

            space = i;
            if (i < a.Length && i > 0 && a[i - 1] == Break)
            {
                a[i] = '\n';
                line = i + 1;
                space = -1;
            }
        }

        return new string(a);
    }

    public static (string Raw, int Caret) Read(string now, string before, int caret, bool breaks = true)
    {
        var head = 0;
        while (head < now.Length && head < before.Length && now[head] == before[head])
            head++;
        var tail = 0;
        while (tail < now.Length - head && tail < before.Length - head && now[^(tail + 1)] == before[^(tail + 1)])
            tail++;

        // Several commands at once, like a pasted macro, stay on lines of their own.
        var commands = now.AsSpan().TrimStart().StartsWith("/");
        var sb = new System.Text.StringBuilder(now.Length + 8);
        var at = caret;
        for (var i = 0; i < now.Length; i++)
        {
            var c = now[i];
            var typed = i >= head && i < now.Length - tail;
            if (c == '\n' && typed && (breaks || (commands && i + 1 < now.Length && now[i + 1] == '/')))
            {
                sb.Append(Break).Append(' ');
                if (i < caret)
                    at++;
            }
            else if (c == Break && !typed && (i + 1 == now.Length || now[i + 1] is not ('\n' or ' ')))
            {
                if (i < caret)
                    at--;
            }
            else
                sb.Append(c == '\n' ? ' ' : c);
        }

        return (sb.ToString(), Math.Clamp(at, 0, sb.Length));
    }
}
