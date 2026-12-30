using System.Text;
using Murmur.Store;

internal static class PackedTests
{
    public delegate void Check(string what, bool ok, object? got = null);

    public static byte[] Pack(params ReadOnlySpan<byte[]> pieces)
    {
        var all = new List<byte>();
        if (pieces.Length < 16)
            all.Add((byte)(0x90 | pieces.Length));
        else
            all.AddRange([0xDC, (byte)(pieces.Length >> 8), (byte)pieces.Length]);
        foreach (var p in pieces)
        {
            all.AddRange([0x92, 0xCC, 0xFF]);
            if (p.Length < 256)
                all.AddRange([0xC4, (byte)p.Length]);
            else
                all.AddRange([0xC5, (byte)(p.Length >> 8), (byte)p.Length]);
            all.AddRange(p);
        }

        return [.. all];
    }

    public static byte[] Pack(ReadOnlySpan<byte> one) => Pack([one.ToArray()]);

    public static byte[] Pack(ReadOnlySpan<byte> one, ReadOnlySpan<byte> two) => Pack([one.ToArray(), two.ToArray()]);

    public static void Run(Check ok)
    {
        string Text(byte[] b) => Encoding.UTF8.GetString(Packed.Open(b));

        // Every length, as some of them look like a letter or a new line.
        ok(
            "packed: any length",
            Enumerable.Range(0, 700).All(n => Text(Pack(Encoding.UTF8.GetBytes(new string('x', n)))) == new string('x', n))
        );
        foreach (var many in new[] { 0, 1, 2, 15, 16, 40, 300 })
        {
            var pieces = Enumerable.Range(0, many).Select(i => Encoding.UTF8.GetBytes($"{i}, ")).ToArray();
            ok($"packed: {many} pieces", Text(Pack(pieces)) == string.Concat(pieces.Select(Encoding.UTF8.GetString)));
        }

        foreach (var plain in new[] { "", "a", "hello", "Üben", "ܐܒܓ", "안녕", "♥", "\n8ill", "สวัสดี", "\u0002H\u0004" })
            ok($"packed: \"{plain}\" is left alone", Text(Encoding.UTF8.GetBytes(plain)) == plain);

        // A colour, a link and the like stay whole, whatever is in them.
        byte[] link = [2, 0x27, 7, 0xCC, 0xFF, 0xC4, 1, 1, 1, 3];
        ok("packed: links stay as they are", Packed.Open(Pack(link, "x"u8.ToArray())).SequenceEqual([.. link, (byte)'x']));

        // With a word put in, the length before it is wrong.
        var filled = Pack("hi "u8, "【?】"u8).ToList();
        var at = filled.IndexOf((byte)'?');
        filled.RemoveAt(at);
        filled.InsertRange(at, "Nice to meet you!"u8.ToArray());
        ok("packed: with auto-translate filled in", Text([.. filled]) == "hi 【Nice to meet you!】", Text([.. filled]));

        for (var cut = 0; cut < 30; cut++)
        {
            var part = Pack("no rush"u8, "take your time"u8)[..cut];
            try
            {
                Packed.Open(part);
            }
            catch (Exception e)
            {
                ok($"packed: cut off after {cut}", false, e.Message);
            }
        }

        var line = new SavedLine();
        var saved =
            $$"""{"T":1766000000,"K":13,"C":"tell","N":"Tam Reed","W":"Phoenix","M":false,"B":"{{Convert.ToBase64String(Pack("sorry, late.."u8))}}","R":null,"H":false,"J":0}""";
        ok(
            "packed: what was imported before reads right",
            line.Read(Encoding.UTF8.GetBytes(saved)) && line.Text is "sorry, late..",
            line.Text.ToString()
        );
        ok("packed: also as a message", line.Message().Text == "sorry, late..");
        if (Environment.GetEnvironmentVariable("REALCHAT") is { } real)
            Real(real);
    }

    private static void Real(string folder)
    {
        var line = new SavedLine();
        var (all, bad, unread) = (0, 0, 0);
        foreach (var file in Directory.GetFiles(folder, "*.jsonl*", SearchOption.AllDirectories))
        {
            using Stream raw = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var lines = new StreamReader(
                file.EndsWith("gz") ? new System.IO.Compression.GZipStream(raw, System.IO.Compression.CompressionMode.Decompress) : raw
            );
            while (lines.ReadLine() is { } l)
            {
                if (!line.Read(Encoding.UTF8.GetBytes(l)))
                {
                    unread++;
                    continue;
                }

                all++;
                var text = line.Message().Text;
                if (text.Any(c => c == '\uFFFD' || (c < ' ' && c is not ('\n' or '\r'))))
                    bad++;
            }
        }

        Console.WriteLine($"REAL passed over {all}, odd {bad}, unread {unread}");
    }
}
