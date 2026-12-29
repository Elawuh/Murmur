using System.Text;
using Lumina.Text;
using Lumina.Text.ReadOnly;

namespace Murmur.Text;

// Most plugins start what they write in chat with their name: "[Lifestream] Done".
public static class PluginTag
{
    private const int Longest = 40;

    public static string Read(string text)
    {
        var s = text.AsSpan().TrimStart();
        if (s.Length < 3 || s[0] != '[')
            return "";
        var end = s[..Math.Min(s.Length, Longest)].IndexOf(']');
        return end < 2 || s[(end + 1)..].TrimStart(": ").IsEmpty ? "" : s[1..end].Trim().ToString();
    }

    // Only the letters and numbers, as plugins aren't strict about how they write their own name.
    public static string Key(string name) => string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    // The message without it. Colours and links around it stay, so they still end where they should.
    public static byte[] Remove(ReadOnlySpan<byte> body)
    {
        var sb = new SeStringBuilder();
        var (inside, after) = (true, false);
        foreach (var p in new ReadOnlySeStringSpan(body))
        {
            if (p.Type != ReadOnlySePayloadType.Text || !(inside || after))
            {
                sb.Append(p);
                continue;
            }

            var s = Encoding.UTF8.GetString(p.Body);
            if (inside)
            {
                var end = s.IndexOf(']');
                if (end < 0)
                    continue;
                (inside, after) = (false, true);
                s = s[(end + 1)..];
            }

            s = s.TrimStart(':', ' ');
            after = s.Length == 0;
            sb.Append(s);
        }

        return sb.ToArray();
    }
}
