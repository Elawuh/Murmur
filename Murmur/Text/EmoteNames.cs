using System.Text;
using System.Text.RegularExpressions;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;
using SeStringBuilder = Lumina.Text.SeStringBuilder;

namespace Murmur.Text;

public static partial class EmoteNames
{
    [GeneratedRegex(@"\p{L}[\p{L}'’\-]*")]
    private static partial Regex Word();

    // Writes the names in an emote through "write". A linked one and one with a world behind it are certain, others are asked about.
    public static byte[] Write(ReadOnlySpan<byte> body, Func<string, bool> isPlayer, Action<SeStringBuilder, string> write)
    {
        var worlds = new HashSet<int>();
        var (n, last) = (0, -1);
        foreach (var p in new ReadOnlySeStringSpan(body))
        {
            if (p.Type == ReadOnlySePayloadType.Text)
                last = n;
            else if (last >= 0 && MessageText.IsWorldIcon(p))
                worlds.Add(last);
            n++;
        }

        var sb = new SeStringBuilder();
        var linked = false;
        n = -1;
        foreach (var p in new ReadOnlySeStringSpan(body))
        {
            n++;
            if (p.Type != ReadOnlySePayloadType.Text)
            {
                if (p.Type == ReadOnlySePayloadType.Macro && p.MacroCode == MacroCode.Link)
                    linked = p.TryGetExpression(out var e) && e.TryGetUInt(out var link) && link == (uint)LinkMacroPayloadType.Character;
                sb.Append(p);
                continue;
            }

            var text = Encoding.UTF8.GetString(p.Body);
            var words = Word().Matches(text);
            var from = 0;
            for (var i = 0; i + 1 < words.Count; i++)
            {
                var (a, b) = (words[i], words[i + 1]);
                if (!char.IsUpper(a.Value[0]) || !char.IsUpper(b.Value[0]) || text[(a.Index + a.Length)..b.Index] != " ")
                    continue;
                var second =
                    b.Value.EndsWith("'s", StringComparison.Ordinal) || b.Value.EndsWith("’s", StringComparison.Ordinal)
                        ? b.Value[..^2]
                        : b.Value;
                var name = $"{a.Value} {second}";
                if (!linked && !(worlds.Contains(n) && b.Index + b.Length == text.Length) && !isPlayer(name))
                    continue;
                sb.Append(text[from..a.Index]);
                write(sb, name);
                from = b.Index + second.Length;
                i++;
            }

            sb.Append(text[from..]);
        }

        return sb.ToArray();
    }
}
