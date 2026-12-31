using System.Runtime.InteropServices;
using System.Text;
using Lumina.Text.ReadOnly;
using Murmur.Text;
using Murmur.UI;

// Compared with the library that Windows has for this.
internal static unsafe class RightToLeftTests
{
    [DllImport("icu.dll", EntryPoint = "ubidi_open")]
    private static extern nint Open();

    [DllImport("icu.dll", EntryPoint = "ubidi_close")]
    private static extern void Close(nint b);

    [DllImport("icu.dll", EntryPoint = "ubidi_setPara")]
    private static extern void SetPara(nint b, char* text, int length, byte level, nint embedding, ref int error);

    [DllImport("icu.dll", EntryPoint = "ubidi_getLevels")]
    private static extern byte* GetLevels(nint b, ref int error);

    [DllImport("icu.dll", EntryPoint = "ubidi_writeReordered")]
    private static extern int Reordered(nint b, char* to, int room, ushort options, ref int error);

    [DllImport("icu.dll", EntryPoint = "u_shapeArabic")]
    private static extern int ShapeArabic(char* from, int length, char* to, int room, uint options, ref int error);

    [DllImport("icu.dll", EntryPoint = "u_charDirection")]
    private static extern int Direction(int c);

    private static byte[] Levels(string text, out string shown)
    {
        var (b, error) = (Open(), 0);
        var to = new char[text.Length];
        fixed (
            char* p = text,
                q = to
        )
        {
            SetPara(b, p, text.Length, 0xFE, 0, ref error);
            var levels = new ReadOnlySpan<byte>(GetLevels(b, ref error), text.Length).ToArray();
            // 2: with brackets turned around.
            shown = new string(to, 0, Reordered(b, q, to.Length, 2, ref error));
            shown = new string(q, 0, shown.Length);
            Close(b);
            return levels;
        }
    }

    private static string Shaped(string text)
    {
        var (to, error) = (new char[text.Length * 2], 0);
        fixed (
            char* p = text,
                q = to
        )
            return new string(q, 0, ShapeArabic(p, text.Length, q, to.Length, 8, ref error));
    }

    public static void Run(Action<string, bool, object?> ok)
    {
        ok("rtl: Hebrew", Bidi.Show("שלום") == "םולש", Bidi.Show("שלום"));
        ok("rtl: a name inside stays", Bidi.Show("שלום Juno 42!") == "!Juno 42 םולש", Bidi.Show("שלום Juno 42!"));
        ok("rtl: nothing else changes", Bidi.Show("hello (there) 42") == "hello (there) 42", null);
        ok("rtl: joined", Bidi.Shaped("سلام") == "\uFEB3\uFEFC\uFEE1", Bidi.Shaped("سلام"));
        ok("rtl: vowel signs are left out", Bidi.Shaped("مَرْ") == Bidi.Shaped("مر"), null);
        var gold = new Lumina.Text.SeStringBuilder().PushColorRgba(0xDA, 0xA5, 0x20, 0xFF).Append("Juno").PopColor().ToArray();
        ok("rtl: a colour is no letter", Bidi.Any(gold) && !RightToLeft.Any(gold), Convert.ToHexString(gold));
        ok("rtl: found in the bytes too", Bidi.Any("a ש"u8) && Bidi.Any("ب"u8) && !Bidi.Any("ｗide \uE03C Հ é"u8), null);

        // How Windows sees each character. Not the ones that are left out, and what is above are pictures.
        int[] same = [0, 1, 13, 2, 5, 3, 4, 6, 9, 10];
        var odd = new List<string>();
        for (var c = 0x20; c < 0xFFFE; c++)
        {
            // Of other languages only what is a letter matters.
            if (c is > 0xFF and < 0x590 or > 0x8FF and < 0xFB1D or >= 0xFE50 and < 0xFE70 or > 0xFF5E)
                continue;
            if (c is >= 0xD800 and <= 0xF8FF or >= 0x7F and < 0xA0 || Bidi.IsLeftOut((char)c) || !Real((char)c))
                continue;
            var (mine, there) = ((int)Bidi.KindOf(c), Direction(c));
            // Marks go with the letter before them.
            if (there is not (17 or 18 or 7 or 8) && same[mine] != there)
                odd.Add($"{c:X4} {Bidi.KindOf(c)} {there}");
        }

        ok("rtl: characters are what Windows says", odd.Count == 0, string.Join(", ", odd.Take(20)) + $" ({odd.Count})");

        var random = new Random(7);
        const string Parts = "אבגשתםابتسلمهوي  abcXYZ  0123456789٠١٢٣ .,:/+-#$%!?()[]{}<>\"'&=*گپچ";
        var (wrong, first, joins, firstJoin) = (0, "", 0, "");
        for (var i = 0; i < 40000; i++)
        {
            var text = new string([.. Enumerable.Range(0, random.Next(1, 24)).Select(_ => Parts[random.Next(Parts.Length)])]).Trim();
            // Without a letter of theirs there is nothing to do.
            if (!Bidi.Any(text))
                continue;
            var kinds = text.Select(c => Bidi.KindOf(c)).ToList();
            var right = Bidi.RunsRight(kinds);
            var mine = Bidi.Levels(kinds, text.ToCharArray(), right);
            var there = Levels(text, out var shown);
            var drawn = string.Concat(Bidi.Order(mine).Select(n => mine[n] % 2 == 1 ? Bidi.Mirror(text[n]) : text[n]));
            if ((!mine.SequenceEqual(there) || drawn != shown) && wrong++ == 0)
                first =
                    $"{string.Join(' ', text.Select(c => ((int)c).ToString("X4")))} | {string.Join("", mine)} | {string.Join("", there)}";
        }

        ok("rtl: the order is what Windows makes of it", wrong == 0, $"{wrong}: {first}");

        const string Letters = "ءآأؤإئابةتثجحخدذرزسشصضطظعغفقكلمنهوىيـ پچژگکی ";
        for (var i = 0; i < 40000; i++)
        {
            var text = new string([.. Enumerable.Range(0, random.Next(1, 12)).Select(_ => Letters[random.Next(Letters.Length)])]);
            // The one that never joins looks the same either way.
            if (Bidi.Shaped(text).Replace('\uFE80', '\u0621') != Shaped(text) && joins++ == 0)
                firstJoin = $"{Hex(text)} | {Hex(Bidi.Shaped(text))} | {Hex(Shaped(text))}";
        }

        ok("rtl: letters join as Windows joins them", joins == 0, $"{joins}: {firstJoin}");

        // Laid out with every letter one wide.
        string Lay(string text, int room) =>
            Plain(RightToLeft.Lay(Encoding.UTF8.GetBytes(text), room, s => Plain(s).Length, w => new string('_', (int)w)));
        ok("rtl: whole words on each line", Lay("אבג דהו זחט", 7) == "והד גבא|____טחז", Lay("אבג דהו זחט", 7));
        ok(
            "rtl: the name stays in front",
            Lay("Juno  \u2068אבג דהו זחט", 13) == "Juno  והד גבא|__________טחז",
            Lay("Juno  \u2068אבג דהו זחט", 13)
        );
        ok("rtl: a long word is broken", Lay("אבגדהוז", 3) == "גבא|והד|__ז", Lay("אבגדהוז", 3));
        ok("rtl: left to right as before", Lay("hello אבג there", 40) == "hello גבא there", Lay("hello אבג there", 40));
        ok("rtl: nothing is lost", Lay("a", 3) == "a" && Lay("", 3) == "" && Lay("א", 0) == "א", null);
        var link = new Lumina.Text.SeStringBuilder()
            .Append("אבג ")
            .PushColorRgba(0xFF00FFFF)
            .PushLinkItem(5, "Potion")
            .Append("Potion (דהו)")
            .PopLink()
            .PopColor()
            .Append(" זחט")
            .ToArray();
        var laid = RightToLeft.Lay(link, 100, s => Plain(s).Length, _ => "");
        ok("rtl: the words of a link", Plain(laid) == "טחז (והד) Potion גבא", Plain(laid));
        var (links, open, inside) = (0, false, "");
        foreach (var p in new ReadOnlySeStringSpan(laid))
        {
            if (p.Type == ReadOnlySePayloadType.Text && open)
                inside += Encoding.UTF8.GetString(p.Body);
            if (p.MacroCode == Lumina.Text.Payloads.MacroCode.Link)
                (open, links) = (!open, links + 1);
        }

        ok("rtl: and only those are in it", links == 2 && inside == "(והד) Potion", (links, inside));

        // Every shape belongs to the letter it is for.
        var stray = new List<string>();
        for (var c = '\u0620'; c < '\u06FF'; c++)
            foreach (var (before, after) in new[] { ('\0', '\0'), ('ب', '\0'), ('\0', 'ب'), ('ب', 'ب') })
                if (
                    Arabic.Shape(before, c, after) is var s
                    && s != c
                    && s != '\0'
                    && s.ToString().Normalize(System.Text.NormalizationForm.FormKC) != c.ToString().Normalize()
                )
                    stray.Add($"{(int)c:X4} {(int)s:X4}");
        ok("rtl: shapes are for their letter", stray.Count == 0, string.Join(", ", stray));
    }

    private static string Plain(byte[] text)
    {
        var to = new StringBuilder();
        foreach (var p in new ReadOnlySeStringSpan(text))
            to.Append(
                p.Type == ReadOnlySePayloadType.Text ? Encoding.UTF8.GetString(p.Body)
                : p.MacroCode == Lumina.Text.Payloads.MacroCode.NewLine ? "|"
                : ""
            );
        return to.ToString();
    }

    private static bool Real(char c) => char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.OtherNotAssigned;

    private static string Hex(string s) => string.Join(' ', s.Select(c => ((int)c).ToString("X4")));
}
