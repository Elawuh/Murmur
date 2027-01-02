using System.Text.RegularExpressions;

namespace Murmur.Text;

public enum CatMode
{
    Off,
    Nyan,
    Meow,
}

// Turns what someone wrote into what a cat would say. The same text always gives the same words.
public static partial class CatSpeak
{
    private static readonly string[][] Meows =
    [
        ["mew", "mrp", "nya"],
        ["meow", "purr", "mrrp", "miau"],
        ["meooow", "mrrrow", "purrrr", "mrreow"],
    ];

    // Words with a cat in them.
    private static readonly Dictionary<string, string> Puns = """
        now meow, yes nyes, yeah nyeah, yep nyep, yup nyup, you mew,
        lol lmeow, lmao lmeow, ouch meowch, wow mrow, perfect purrfect, perfectly purrfectly,
        person purrson, personal purrsonal, personally purrsonally, perhaps purrhaps, permission purrmission, purpose purrpose,
        purple purrple, percent purrcent, perform purrform, performance purrformance, purchase purrchase, perfume purrfume,
        pardon purrdon, paradise purradise, prefer purrfer, prepare purrpare, prepared purrpared, pretty purrty,
        problem purroblem, problems purroblems, probably purrobably, super supurr, surprise surpurrise, expert expurrt,
        experience expurrience, support suppurrt, report repurrt, opportunity opurrtunity, awesome pawsome, possible pawsible,
        impossible impawsible, possibly pawsibly, positive pawsitive, party pawty, parties pawties, pause paws,
        power pawer, powerful pawerful, please pawlease, important impawtant, potion pawtion, potions pawtions,
        computer compawter, pathetic pawthetic, apologies apawlogies, apologise apawlogise, apologize apawlogize, for fur,
        before befur, forever furrever, forget furget, forgot furgot, forgive furgive, first furst,
        further furrther, friend furriend, friends furriends, friendly furriendly, furious furrious, comfort comfurt,
        comfortable comfurtable, effort effurt, unfortunately unfurtunyately, amazing ameowzing, moment meowment, morning meowning,
        mountain meowntain, mountains meowntains, mount meownt, mounts meownts, money meowney, movie meowvie,
        maybe meowbe, magnificent meowgnificent, marvelous meowvelous, marvellous meowvellous, music mewsic, beautiful mewtiful,
        community commewnity, amused amewsed, amusing amewsing, moogle mewgle, moogles mewgles, mood mewd,
        future fewture, clever clawver, kidding kitten, attitude cattitude,
        congrats concats, congratulations concatulations, actually catually,
        tell tail, everyone everymao, anyone anymao, someone somemao,
        one mao, ones maos, more maore, anymore anymaore, most maost, almost almaost, tomorrow tomaorrow, mouse maose, moon maoon, monster maonster, monsters maonsters, emote emaote, emotes emaotes, magic maogic, mage maoge, mages maoges, master maoster, market maorket, human hooman, humans hoomans
        """.Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p =>
        p.Split(' ')
    ).ToDictionary(p => p[0], p => p[1]);

    private static readonly HashSet<string> Made = [.. Puns.Values];

    // What isn't a word: phrases, <t>, emoji, commands, links. Then the words.
    [GeneratedRegex(
        @"(?<keep>«[^»]*»|<[^<>\s]{1,16}>|:[A-Za-z0-9_+\-]+:|(?<!\S)/\w+)"
            + @"|(?<link>(?:https?://|www\.)\S+|\b[\w\-]+(?:\.[\w\-]+)*\.(?:com|net|org|gg|io|tv|moe|xyz|dev|app)\b(?:/\S*)?)"
            + @"|(?<word>[\p{L}\p{N}][\p{L}\p{M}\p{N}'’]*)",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex Piece();

    [GeneratedRegex("n(?=[aiou]|e(?!$))", RegexOptions.IgnoreCase)]
    private static partial Regex Nya();

    [GeneratedRegex(@"^(.*?)([.!?~…。！？]*)$", RegexOptions.Singleline)]
    private static partial Regex Ending();

    [GeneratedRegex(@"\bnya$", RegexOptions.IgnoreCase)]
    private static partial Regex Said();

    public static string Turn(string text, CatMode mode, IEnumerable<string> names)
    {
        if (mode == CatMode.Off || text.Trim().Length == 0)
            return text;
        var people = names.Where(n => n.Length > 1).ToList();
        var first = people.Select(n => n.Split(' ')[0]).ToHashSet();
        var taken = people.SelectMany(n => Places(text, n)).ToList();
        var (any, link) = (false, false);
        var turned = Piece()
            .Replace(text, m =>
            {
                link = m.Groups["link"].Success && m.Index + m.Length == text.TrimEnd().Length;
                if (!m.Groups["word"].Success)
                    return m.Value;
                if (m.Value.Any(char.IsDigit) || first.Contains(m.Value) || taken.Any(t => m.Index >= t.From && m.Index < t.To))
                    return m.Value;
                any = true;
                return mode == CatMode.Nyan ? Nyan(m.Value) : Meow(m.Value);
            });
        return any && mode == CatMode.Nyan ? End(turned, link) : turned;
    }

    private static IEnumerable<(int From, int To)> Places(string text, string name)
    {
        for (var at = 0; (at = text.IndexOf(name, at, StringComparison.OrdinalIgnoreCase)) >= 0; at += name.Length)
            yield return (at, at + name.Length);
    }

    private static string Nyan(string word)
    {
        // The start of "you're" is a word as well.
        var end = word.IndexOfAny(['\'', '’']);
        var start = end > 0 ? word[..end] : word;
        var little = start.ToLowerInvariant();
        return Made.Contains(little) ? word
            : Puns.TryGetValue(little, out var pun) ? AsLoud(start, pun) + word[start.Length..]
            : WithNya(word);
    }

    // With big letters where the word had them.
    private static string AsLoud(string word, string sound) =>
        word.Length > 1 && !word.Any(char.IsLower) && word.Any(char.IsUpper) ? sound.ToUpperInvariant()
        : char.IsUpper(word[0]) ? char.ToUpperInvariant(sound[0]) + sound[1..]
        : sound;

    private static string WithNya(string word) =>
        Nya()
            .Replace(word, m => m.Value + (m.Value == "N" && char.IsUpper(word[m.Index + 1]) ? 'Y' : 'y'))
            .Replace("な", "にゃ")
            .Replace("ナ", "ニャ");

    private static string Meow(string word)
    {
        if (word[0] is >= '\u3040' and <= '\u9FFF')
            return word.Length > 3 ? "にゃーん" : "にゃ";
        if (Meows.Any(some => some.Contains(word.ToLowerInvariant())))
            return word;
        var some = Meows[
            word.Length switch
            {
                < 3 => 0,
                < 6 => 1,
                _ => 2,
            }
        ];
        var sound = some[word.ToLowerInvariant().Sum(c => c) % some.Length];
        return AsLoud(word, sound);
    }

    private static string End(string text, bool link)
    {
        var end = text.TrimEnd();
        var (said, marks) = link ? (end, "") : (Ending().Match(end).Groups[1].Value.TrimEnd(' ', ','), Ending().Match(end).Groups[2].Value);
        if (Said().IsMatch(said))
            return text;
        var nya = said.Count(char.IsUpper) > 2 && !said.Any(char.IsLower) ? "NYA" : "nya";
        var comma = !link && (char.IsLetterOrDigit(said[^1]) || said[^1] is '»' or '>') ? ", " : " ";
        return said + comma + nya + (marks is "" or "." ? "~" : marks);
    }
}
