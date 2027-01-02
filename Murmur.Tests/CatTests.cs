using Murmur.Text;

internal static class CatTests
{
    public static void Run(Action<string, bool, object?> ok)
    {
        string[] names = ["Nell Ashby", "Juno Farrow"];
        void Is(CatMode mode, string text, string cat)
        {
            var got = CatSpeak.Turn(text, mode, names);
            ok($"cats: {mode} {text}", got == cat, got);
        }

        void Nyan(string text, string cat) => Is(CatMode.Nyan, text, cat);
        Is(CatMode.Off, "I need a nap", "I need a nap");
        Nyan("I need a nap now", "I nyeed a nyap meow, nya~");
        Nyan("No.", "Nyo, nya~");
        Nyan("Yes, perfect!", "Nyes, purrfect, nya!");
        Nyan("you're awesome", "mew're pawsome, nya~");
        Nyan("PARTY now?", "PAWTY meow, nya?");
        Nyan("Perhaps", "Purrhaps, nya~");
        Nyan("partying", "partying, nya~");
        Nyan("because history", "because history, nya~");
        Nyan("Everyone should update", "Everymao should update, nya~");
        Nyan("anyone or someone?", "anymao or somemao, nya?");
        Nyan("No one", "Nyo mao, nya~");
        Nyan("good meowning", "good meowning, nya~");
        Nyan("fine, one more?", "fine, mao maore, nya?");
        Nyan("not now!!", "nyot meow, nya!!");
        Nyan("hm...", "hm, nya...");
        Nyan("NO WAY", "NYO WAY, NYA~");
        Nyan("nyot nyow, nya~", "nyot nyow, nya~");
        Nyan("see https://example.com/nap", "see https://example.com/nap nya~");
        Nyan("no :banana:", "nyo :banana: nya~");
        Nyan("Nell Ashby, no", "Nell Ashby, nyo, nya~");
        Nyan("Nell no <t>", "Nell nyo <t>, nya~");
        Nyan("«Nice to meet you.» now", "«Nice to meet you.» meow, nya~");
        Nyan("type /nap now", "type /nap meow, nya~");
        Nyan("https://example.com/nap", "https://example.com/nap");
        Nyan(":banana:", ":banana:");
        Nyan("?!", "?!");
        Nyan("p12s", "p12s");
        Nyan("", "");
        Nyan("なに", "にゃに, nya~");

        string Meow(string text) => CatSpeak.Turn(text, CatMode.Meow, names);
        foreach (var text in new[] { "I need a nap, really!", "HELLO there", "Don't", "hm... ok?" })
        {
            var cat = Meow(text);
            ok(
                "cats: meow " + text,
                cat != text
                    && cat.Where(c => !char.IsLetter(c) && c != '\'').SequenceEqual(text.Where(c => !char.IsLetter(c) && c != '\'')),
                cat
            );
            ok("cats: the same every time, " + text, Meow(text) == cat && Meow(cat) == cat, Meow(cat));
        }

        ok("cats: loud", Meow("HELLO") is var loud && loud == loud.ToUpperInvariant(), Meow("HELLO"));
        ok("cats: a big letter first", char.IsUpper(Meow("Hello")[0]) && char.IsLower(Meow("Hello")[1]), Meow("Hello"));
        const string Kept = "<t> «Nice to meet you.» :fox: https://example.com/a Juno Farrow";
        ok("cats: what isn't a word stays", Meow(Kept) == Kept, Meow(Kept));
    }
}
