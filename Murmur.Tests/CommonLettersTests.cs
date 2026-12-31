using Murmur.Text;

internal static class CommonLettersTests
{
    public static void Run(Action<string, bool, object?> ok)
    {
        static int Count(ushort[] r) => Enumerable.Range(0, r.Length / 2).Sum(i => r[(i * 2) + 1] - r[i * 2] + 1);
        var (korean, simple, traditional) = (CommonLetters.Korean.Value, CommonLetters.Simplified.Value, CommonLetters.Traditional.Value);
        ok("letters: 2350 common Korean ones", Count(korean) == 2350, Count(korean));
        ok("letters: 3755 in simplified Chinese", Count(simple) == 3755, Count(simple));
        ok("letters: 5401 in traditional Chinese", Count(traditional) == 5401, Count(traditional));
        ok("letters: a Korean greeting", "안녕하세요반갑습니다".All(c => CommonLetters.Has(korean, c)), null);
        ok("letters: a Chinese one", "你们好请问在哪里谢谢".All(c => CommonLetters.Has(simple, c)), null);
        ok("letters: and in traditional", "你們好請問在哪裡謝謝".All(c => CommonLetters.Has(traditional, c)), null);
        ok(
            "letters: rare ones and others aren't among them",
            !"㐂aéねス。".Any(c => CommonLetters.Has(simple, c) || CommonLetters.Has(traditional, c) || CommonLetters.Has(korean, c)),
            null
        );
        ok("letters: Japanese kana isn't asked for", !"ねこスプラ、。！".Any(CommonLetters.IsOne), null);
        foreach (var r in new[] { korean, simple, traditional })
            ok(
                "letters: ranges in order, with a 0 at the end",
                r[^1] == 0 && r.SkipLast(1).Zip(r.SkipLast(1).Skip(1)).All(p => p.First <= p.Second),
                null
            );
        ok(
            "letters: neighbours share a range",
            CommonLetters.Ranges("一丁七").SequenceEqual<ushort>([0x4E00, 0x4E01, 0x4E03, 0x4E03, 0]),
            null
        );
    }
}
