using System.Globalization;
using System.Text.RegularExpressions;
using Dalamud.Game.Text;

namespace Murmur.Core;

public readonly partial record struct Loot(int Items, long Gil, long Exp, string Other = "", long Others = 0)
{
    private const string Number = @"(\d{1,3}(?:[.,\s\u00A0\u202F]\d{3})+(?!\d)|\d+)";

    public static Loot? Read(XivChatType type, string text, uint item)
    {
        if (type is not (XivChatType.LootNotice or XivChatType.Progress or XivChatType.Gathering))
            return null;
        // "(+50%)" is a bonus that is already counted.
        var s = Bonus().Replace(text, "").Trim();
        if (type == XivChatType.Progress)
        {
            if (!MyExp().IsMatch(s) || Special().IsMatch(s) || First().Match(s) is not { Success: true } n)
                return null;
            return new Loot(0, 0, Parse(n.Value));
        }

        if (item == 0)
        {
            var (gil, exp) = (GilText().Match(s), ExpText().Match(s));
            if (gil.Success || exp.Success)
                return new Loot(0, gil.Success ? Parse(gil.Groups[1].Value) : 0, exp.Success ? Parse(exp.Groups[1].Value) : 0);
        }

        var got = Got().Match(s);
        if (!got.Success && !(type == XivChatType.Gathering && item != 0))
            return null;
        var rest = (got.Success ? got.Groups["what"].Value : s).Trim().TrimEnd('.', '!', '。');
        var many = Leading().Match(rest) is { Success: true } a ? a : Trailing().Match(rest);
        var count = many.Success ? Parse(many.Groups[1].Value) : 1;
        // Item numbers below 100 are money of some kind, after the crystals.
        if (item is >= 20 and < 100 || item == 0)
        {
            var name = (many.Success ? rest.Remove(many.Index, many.Length) : rest).Trim();
            return name.Length > 0 && many.Success ? new Loot(0, 0, 0, name, count) : null;
        }

        return new Loot((int)Math.Min(count, 99999), 0, 0);
    }

    private static long Parse(string s) =>
        long.TryParse(string.Concat(s.Where(char.IsAsciiDigit)), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    [GeneratedRegex(@"[(（]\+[^)）]*[)）]")]
    private static partial Regex Bonus();

    [GeneratedRegex(
        @"^You (gain|earn|acquire|receive) .*experience point|^Deine Routine .*steigt um|^Du (hast|erhältst) .*Routine|^Vous (gagnez|obtenez|recevez) .*expérience|経験値を",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex MyExp();

    [GeneratedRegex(
        @"PvP|elemental|island|Series|Phantom|Elementar|Insel|Serien|élémentaire|insulaire|エレメンタル|無人島|サポート|シリーズ",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Special();

    [GeneratedRegex(Number)]
    private static partial Regex First();

    [GeneratedRegex(Number + @"\s*(?:gils?\b|ギル)", RegexOptions.IgnoreCase)]
    private static partial Regex GilText();

    [GeneratedRegex(Number + @"\s*(?:experience point|Routine\b|points? d['’]expérience|(?:ポイント)?の?経験値)", RegexOptions.IgnoreCase)]
    private static partial Regex ExpText();

    [GeneratedRegex(
        @"^(?:You obtain (?<what>.+)|Du hast (?<what>.+) erhalten\.?|Vous obtenez (?<what>.+)|(?<what>[^は]+?)を(?:手に入れた|入手した).*)$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline
    )]
    private static partial Regex Got();

    [GeneratedRegex("^" + Number + @"\s+")]
    private static partial Regex Leading();

    [GeneratedRegex("[×x]" + Number + "$")]
    private static partial Regex Trailing();
}
