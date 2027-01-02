using System.Globalization;
using System.Text.RegularExpressions;
using Murmur.Core;
using Murmur.UI;

namespace Murmur;

// A theme and the colours of channels as a line of text, to give to someone else. Never anything about players.
public sealed partial record ThemeText(string Name, OwnTheme? Own, Dictionary<string, uint> Colours)
{
    private const string Start = "Murmur theme:";
    private const int Longest = 4000;

    private static readonly string[] Shared =
    [
        Convs.Near,
        Convs.Company,
        Convs.Party,
        "ls",
        "cw",
        "tell",
        Convs.Novice,
        Convs.Pvp,
        Convs.Alerts,
        "yell",
        "shout",
        "alliance",
        "emote",
        "rp:speech",
        "rp:action",
        "rp:ooc",
        .. Enum.GetValues<JobRole>().Where(r => r != JobRole.None).Select(Theme.Key),
    ];

    public static bool IsShared(string key) => Shared.Contains(key);

    public static string Write(Configuration c)
    {
        var parts = new List<string> { Start };
        if (c.Theme == Theme.OwnName)
            parts.AddRange(Parts(c.MyTheme).Select(p => $"{p.Name}={Hex(p.Colour)}"));
        else
            parts.Add(c.Theme);
        parts.AddRange(Shared.Where(c.Colours.ContainsKey).Select(k => $"{k}={Hex(c.Colours[k])}"));
        return string.Join(' ', parts);
    }

    public static ThemeText? Read(string text)
    {
        var from = text.Length > Longest ? -1 : text.IndexOf(Start, StringComparison.OrdinalIgnoreCase);
        if (from < 0)
            return null;
        var rest = text[(from + Start.Length)..];
        var colours = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Colour().Matches(rest))
            colours[m.Groups[1].Value] = Value(m.Groups[2].Value);
        var picked = Shared.Where(colours.ContainsKey).ToDictionary(k => k, k => colours[k]);
        var first = rest.TrimStart().Split([' ', '\r', '\n', '`'], 2)[0];
        if (Theme.All.FirstOrDefault(t => t.Name.Equals(first, StringComparison.OrdinalIgnoreCase)) is { } known)
            return new ThemeText(known.Name, null, picked);
        var names = Parts(new OwnTheme()).Select(p => p.Name).ToList();
        if (!names.TrueForAll(colours.ContainsKey))
            return null;
        return new ThemeText(
            Theme.OwnName,
            new OwnTheme
            {
                Bg = colours["back"],
                Side = colours["side"],
                Raise = colours["message"],
                Ink = colours["text"],
                Dim = colours["faint"],
                Accent = colours["accent"],
            },
            picked
        );
    }

    // Everything that can be shared, so that it looks the same. A linkshell's own colour stays.
    public void Use(Configuration c)
    {
        c.Theme = Name;
        if (Own is not null)
            c.MyTheme = Own;
        foreach (var key in Shared)
            c.Colours.Remove(key);
        foreach (var (key, colour) in Colours)
            c.Colours[key] = colour;
    }

    private static IEnumerable<(string Name, uint Colour)> Parts(OwnTheme t) =>
        [("back", t.Bg), ("side", t.Side), ("message", t.Raise), ("text", t.Ink), ("faint", t.Dim), ("accent", t.Accent)];

    private static string Hex(uint c) => $"{c & 255:x2}{(c >> 8) & 255:x2}{(c >> 16) & 255:x2}";

    private static uint Value(string hex)
    {
        var v = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return 0xFF000000 | ((v & 0xFF) << 16) | (v & 0xFF00) | (v >> 16);
    }

    [GeneratedRegex(@"([a-z:]+)=([0-9a-f]{6})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Colour();
}
