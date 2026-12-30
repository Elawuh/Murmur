using System.Text;

namespace Murmur.Text;

// Arabic letters change with their neighbours, which fonts here don't do by themselves.
public static class Arabic
{
    // Each letter with where its shapes start and how many it has: alone, end, start, middle.
    private static readonly Dictionary<char, (char First, int Count)> Shapes = Table();

    private const char Lam = '\u0644',
        Stretch = '\u0640',
        Joiner = '\u200D';

    public static bool Is(char c) => c is (>= '\u0600' and <= '\u06FF') or (>= '\uFB50' and <= '\uFDFF') or (>= '\uFE70' and <= '\uFEFC');

    // Vowel signs and the like, which would sit in the wrong place without help from the font.
    public static bool IsSign(char c) =>
        c
            is (>= '\u0610' and <= '\u061A')
                or (>= '\u064B' and <= '\u065F')
                or '\u0670'
                or (>= '\u06D6' and <= '\u06DC')
                or (>= '\u06DF' and <= '\u06E4')
                or '\u06E7'
                or '\u06E8'
                or (>= '\u06EA' and <= '\u06ED');

    // The shape of the letter between these two, 0 for the second half of a pair that is written as one.
    // Signs have to be gone already.
    public static char Shape(char before, char c, char after)
    {
        if (c is '\u0622' or '\u0623' or '\u0625' or '\u0627' && before == Lam)
            return '\0';
        var joined = JoinsAfter(before) && JoinsBefore(c);
        if (c == Lam && Pair(after) is var pair and > '\0')
            return joined ? (char)(pair + 1) : pair;
        if (!Shapes.TryGetValue(c, out var s))
            return c;
        var goesOn = s.Count == 4 && JoinsBefore(after);
        return (char)(
            s.First
            + (joined, goesOn) switch
            {
                (true, true) => 3,
                (false, true) => 2,
                (true, false) when s.Count > 1 => 1,
                _ => 0,
            }
        );
    }

    private static char Pair(char alef) =>
        alef switch
        {
            '\u0622' => '\uFEF5',
            '\u0623' => '\uFEF7',
            '\u0625' => '\uFEF9',
            '\u0627' => '\uFEFB',
            _ => '\0',
        };

    private static bool JoinsAfter(char c) => c is Stretch or Joiner || (Shapes.TryGetValue(c, out var s) && s.Count == 4);

    private static bool JoinsBefore(char c) => c is Stretch or Joiner || (Shapes.TryGetValue(c, out var s) && s.Count > 1);

    private static Dictionary<char, (char, int)> Table()
    {
        var all = new Dictionary<char, (char, int)>();
        void Run(char first, string letters, string counts)
        {
            for (var i = 0; i < letters.Length; i++)
            {
                all[letters[i]] = (first, counts[i] - '0');
                first += (char)(counts[i] - '0');
            }
        }

        Run('\uFE80', "\u0621\u0622\u0623\u0624\u0625\u0626\u0627\u0628\u0629\u062A\u062B\u062C\u062D\u062E", "12222424244444");
        Run('\uFEA9', "\u062F\u0630\u0631\u0632\u0633\u0634\u0635\u0636\u0637\u0638\u0639\u063A", "222244444444");
        Run('\uFED1', "\u0641\u0642\u0643\u0644\u0645\u0646\u0647\u0648\u0649\u064A", "4444444224");
        // Persian, Urdu and other languages.
        Run('\uFB50', "\u0671\u067B\u067E\u0680\u067A\u067F\u0679\u06A4\u06A6\u0684\u0683\u0686\u0687", "2444444444444");
        Run(
            '\uFB82',
            "\u068D\u068C\u068E\u0688\u0698\u0691\u06A9\u06AF\u06B3\u06B1\u06BA\u06BB\u06C0\u06C1\u06BE\u06D2\u06D3",
            "22222244442424422"
        );
        Run('\uFBD3', "\u06AD\u06C7\u06C6\u06C8", "4222");
        Run('\uFBDE', "\u06CB\u06C5\u06C9\u06D0", "2224");
        Run('\uFBFC', "\u06CC", "4");
        return all;
    }
}
