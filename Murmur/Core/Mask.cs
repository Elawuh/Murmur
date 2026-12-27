using System.Text;
using System.Text.RegularExpressions;

namespace Murmur.Core;

public sealed partial class Mask
{
    private const char First = '\uF100',
        Last = '\uF6FF';

    public bool On;
    private readonly List<string> bars = [];
    private readonly Dictionary<string, char> slots = [];
    private readonly Dictionary<string, string> pairs = [],
        parts = [];
    private readonly HashSet<string> known = [],
        knownParts = [];

    public static bool InRange(char c) => c is >= First and <= Last;

    public bool IsBar(char c) => InRange(c) && c - First < bars.Count;

    public string Who(char bar) => IsBar(bar) ? bars[bar - First] : "";

    public void Clear()
    {
        bars.Clear();
        slots.Clear();
        pairs.Clear();
        parts.Clear();
        known.Clear();
        knownParts.Clear();
    }

    public bool Learn(string name, bool alone)
    {
        if (name.Length == 0)
            return false;
        var news = false;
        var words = name.Split(' ');
        if (known.Add(name))
        {
            news = true;
            pairs.TryAdd(name.ToLowerInvariant(), name);
            if (words is [{ Length: > 1 } a, { Length: > 1 } b] && !name.Contains('.'))
                foreach (var f in new[] { $"{a} {b[0]}.", $"{a[0]}. {b}", $"{a[0]}. {b[0]}." })
                    pairs.TryAdd(f.ToLowerInvariant(), name);
        }

        if (!alone || !knownParts.Add(name))
            return news;
        foreach (var w in words)
            if (w.Length >= 3)
                parts.TryAdd(w, name);
        return true;
    }

    public string Name(string name)
    {
        if (!On || name.Length == 0)
            return name;
        Learn(name, true);
        return Bar(name);
    }

    public string FirstName(string name) => On ? Name(name) : name.Split(' ')[0];

    private string Bar(string name)
    {
        if (pairs.TryGetValue(name.ToLowerInvariant(), out var full))
            name = full;
        if (slots.TryGetValue(name, out var c))
            return c.ToString();
        if (bars.Count <= Last - First)
        {
            c = (char)(First + bars.Count);
            bars.Add(name);
        }
        else
            c = Last;
        slots[name] = c;
        return c.ToString();
    }

    [GeneratedRegex(@"\p{L}[\p{L}'’\-]*\.?")]
    private static partial Regex Word();

    [GeneratedRegex(@"(\p{L}[\p{L}'’\-]*\.? \p{L}[\p{L}'’\-]*\.?)$")]
    private static partial Regex LastTwo();

    public string Text(string text, Kind kind) => Text(text, kind, false, out _);

    public string Text(string text, Kind kind, bool nameLast, out bool endsHidden)
    {
        endsHidden = false;
        if (!On || text.Length == 0)
            return text;
        if (nameLast && LastTwo().Match(text) is { Success: true } l)
            Learn(l.Value, false);
        var words = Word().Matches(text);
        var sb = new StringBuilder();
        var pos = 0;
        for (var i = 0; i < words.Count; i++)
        {
            var a = words[i];
            if (a.Index < pos)
                continue;
            var (who, end) = ("", 0);
            if (i + 1 < words.Count && words[i + 1] is var b && b.Index == a.Index + a.Length + 1 && text[b.Index - 1] == ' ')
            {
                foreach (var form in Forms(b.Value))
                    if (pairs.TryGetValue($"{a.Value} {form}".ToLowerInvariant(), out var name))
                    {
                        (who, end) = (name, b.Index + form.Length);
                        break;
                    }
                if (who.Length == 0 && kind == Kind.Emote && char.IsUpper(a.Value[0]) && char.IsUpper(b.Value[0]))
                {
                    var form = b.Value is [_, '.'] ? b.Value : Forms(b.Value).Last();
                    (who, end) = ($"{a.Value} {form}", b.Index + form.Length);
                    Learn(who, false);
                }
            }

            if (who.Length == 0 && kind == Kind.Talk && char.IsUpper(a.Value[0]))
                foreach (var form in Forms(a.Value))
                    if (parts.TryGetValue(form, out var name))
                    {
                        (who, end) = (name, a.Index + form.Length);
                        break;
                    }
            if (who.Length == 0)
                continue;
            sb.Append(text, pos, a.Index - pos).Append(Bar(who));
            pos = end;
            if (pos < text.Length && text[pos] == '@')
            {
                pos++;
                while (pos < text.Length && char.IsLetter(text[pos]))
                    pos++;
            }
        }

        endsHidden = pos > 0 && pos == text.Length;
        return pos == 0 ? text : sb.Append(text, pos, text.Length - pos).ToString();
    }

    private static IEnumerable<string> Forms(string word)
    {
        yield return word;
        var bare = word.TrimEnd('.');
        if (bare.Length != word.Length)
            yield return bare;
        if (bare.Length > 2 && bare[^1] == 's' && bare[^2] is '\'' or '’')
            yield return bare[..^2];
    }

    public string Plain(string text) => text.Any(IsBar) ? string.Concat(text.Select(c => IsBar(c) ? "█████" : c.ToString())) : text;

    public enum Kind
    {
        Event,
        Talk,
        Emote,
    }
}
