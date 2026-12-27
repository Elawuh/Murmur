using System.Text.RegularExpressions;

namespace Murmur.Core;

public static partial class SpellText
{
    private static readonly HashSet<string> Chat = new(StringComparer.OrdinalIgnoreCase)
    {
        "afk",
        "brb",
        "bbl",
        "gpose",
        "gposing",
        "gposes",
        "glam",
        "glams",
        "glamour",
        "glamours",
        "glamming",
        "msq",
        "ilvl",
        "dps",
        "aoe",
        "aoes",
        "dot",
        "dots",
        "hot",
        "hots",
        "gcd",
        "ogcd",
        "cwls",
        "uwu",
        "owo",
        "nya",
        "omg",
        "omw",
        "btw",
        "idk",
        "idc",
        "imo",
        "imho",
        "tbh",
        "ngl",
        "gg",
        "ggs",
        "ty",
        "tysm",
        "tyvm",
        "tyfp",
        "np",
        "yw",
        "wtf",
        "lol",
        "lmao",
        "lmfao",
        "rofl",
        "xd",
        "kk",
        "pls",
        "plz",
        "ppl",
        "rn",
        "jk",
        "gz",
        "grats",
        "gratz",
        "wb",
        "dc",
        "dced",
        "pf",
        "pvp",
        "pve",
        "hq",
        "nq",
        "ooc",
        "irl",
        "rp",
        "rper",
        "rpers",
        "rping",
        "erp",
        "dm",
        "dms",
        "ig",
        "nvm",
        "ofc",
        "thx",
        "tho",
        "gonna",
        "wanna",
        "gotta",
        "kinda",
        "sorta",
        "lemme",
        "gimme",
        "dunno",
        "ain't",
        "y'all",
        "cya",
        "gn",
        "gm",
        "ez",
        "bis",
        "raidwide",
        "raidwides",
        "tankbuster",
        "tankbusters",
        "enrage",
        "prog",
        "progging",
        "pug",
        "pugs",
        "alt",
        "alts",
        "sprout",
        "sprouts",
        "omni",
        "mitigations",
        "respec",
        "relog",
        "relogging",
        "teleporter",
        "xpac",
        "emote",
        "emotes",
        "emoting",
        "mog",
        "macro",
        "macros",
        "penumbra",
        "glamourer",
        "lightless",
        "discord",
        "sus",
        "yep",
        "yup",
        "nope",
        "nah",
        "yeah",
        "yay",
        "ooh",
        "aww",
        "aw",
        "ugh",
        "mhm",
        "hmm",
        "hm",
        "mm",
        "eh",
        "heh",
        "hehe",
        "ah",
        "oh",
        "oof",
        "welp",
        "ayy",
        "cos",
        "cuz",
        "coz",
        "til",
        "vs",
    };

    [GeneratedRegex(
        @"«[^»]*»|:[a-z0-9_+\-]+:|<[^<>\s]*>|(?:https?://|www\.)\S+|\S+\.(?:com|net|org|gg|io|tv)\b\S*|\S*@\S*|#\S+|\S*\d\S*",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Skip();

    [GeneratedRegex(@"\p{L}+(?:['’]\p{L}+)*")]
    private static partial Regex Letters();

    // "soooo", "hahaha"
    [GeneratedRegex(@"(\p{L})\1\1|^(?:h+[aeiu]+){2,}h*$", RegexOptions.IgnoreCase)]
    private static partial Regex Drawn();

    public static List<Word> Words(string text)
    {
        var found = new List<Word>();
        if (text.StartsWith('/'))
            return found;
        var skip = Skip().Matches(text);
        foreach (Match m in Letters().Matches(text))
        {
            if (skip.Any(s => m.Index < s.Index + s.Length && m.Index + m.Length > s.Index))
                continue;
            var w = m.Value;
            if (w.Length < 2 || Chat.Contains(w.Replace('’', '\'')) || Drawn().IsMatch(w))
                continue;
            // Abbreviations, and "w-what" or "wha-" of someone stammering or cut off.
            if (w.Length <= 5 && w.All(char.IsUpper))
                continue;
            var end = m.Index + m.Length;
            if (end < text.Length && text[end] == '-' && (w.Length <= 2 || end + 1 == text.Length || !char.IsLetter(text[end + 1])))
                continue;
            // "walkin'"
            if (end < text.Length && text[end] is '\'' or '’' && w.EndsWith("in", StringComparison.OrdinalIgnoreCase))
                continue;
            if (char.IsUpper(w[0]) && !StartsSentence(text, m.Index))
                continue;
            found.Add(new Word(m.Index, w));
        }

        return found;
    }

    private static bool StartsSentence(string text, int at)
    {
        for (var i = at - 1; i >= 0; i--)
        {
            if (char.IsWhiteSpace(text[i]) || text[i] is '"' or '“' or '”' or '*' or '(' or '\'' or '‘')
                continue;
            return text[i] is '.' or '!' or '?' or '…' or SoftWrap.Break or ':';
        }

        return true;
    }

    public static IEnumerable<string> Forms(string word)
    {
        word = word.Replace('’', '\'').ToLowerInvariant();
        yield return word;
        if (word.EndsWith("'s", StringComparison.Ordinal))
            yield return word[..^2];
        else if (word.Length > 3 && word[^1] == 's')
            yield return word[..^1];
    }

    public static IEnumerable<string> Split(string name) =>
        Letters().Matches(name).Where(m => m.Length > 2).Select(m => m.Value.Replace('’', '\'').ToLowerInvariant());

    public readonly record struct Word(int Start, string Text)
    {
        public int End => Start + Text.Length;
    }
}
