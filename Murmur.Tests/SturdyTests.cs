using System.Globalization;
using System.Text;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Store;

// Things that only go wrong on somebody else's PC.
internal static class SturdyTests
{
    public static void Run(Action<string, bool, object?> ok)
    {
        ThaiYears(ok);
        LateDelete(ok);
        OtherDigits(ok);
        BadTimes(ok);
        TwiceTheSameCommand(ok);
    }

    private static ChatMessage Said(string text, DateTime at) =>
        new()
        {
            Time = at,
            Type = XivChatType.Say,
            Conv = Convs.Near,
            Name = "Juno Farrow",
            World = "W",
            Body = Encoding.UTF8.GetBytes(text),
            Text = text,
        };

    private static string Folder() => Directory.CreateTempSubdirectory("murmur").FullName;

    private static void ThaiYears(Action<string, bool, object?> ok)
    {
        var (was, dir) = (CultureInfo.CurrentCulture, Folder());
        CultureInfo.CurrentCulture = new CultureInfo("th-TH");
        try
        {
            var folder = Path.Combine(dir, "Wren@W");
            Directory.CreateDirectory(folder);
            var old = DateTime.Today.AddDays(-2).AddHours(12);
            // The way it was saved before.
            File.WriteAllText(
                Path.Combine(folder, old.ToString("yyyy-MM-dd") + ".jsonl"),
                SavedLine.Write(Said("from before", old)) + "\n"
            );
            using (var h = new History(dir, (e, _) => throw e))
                h.Add("Wren@W", Said("from today", DateTime.Now));
            var names = Directory.GetFiles(folder, "*.jsonl").Select(Path.GetFileNameWithoutExtension).Order().ToList();
            string[] wanted = [Usual(old), Usual(DateTime.Now)];
            ok("years: saved under the usual year in Thailand, old ones too", names.SequenceEqual(wanted), string.Join(", ", names));
            using var again = new History(dir, (e, _) => throw e);
            var back = again.Load("Wren@W", 10);
            ok("years: in the right order", back.Select(m => m.Text).SequenceEqual(["from before", "from today"]), back.Count);
            var line = LogReader.AsText(back[0], "Say");
            ok("years: also in a text file", line.StartsWith($"[{Usual(old)} "), line);
        }
        finally
        {
            CultureInfo.CurrentCulture = was;
            Directory.Delete(dir, true);
        }

        static string Usual(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static void LateDelete(Action<string, bool, object?> ok)
    {
        var dir = Folder();
        using (var h = new History(dir, (e, _) => throw e))
        {
            for (var i = 0; i < 3000; i++)
                h.Add("Wren@W", Said("private " + i, DateTime.Now));
            h.DeleteAll();
            h.Add("Wren@W", Said("afterwards", DateTime.Now));
        }

        var left = string.Concat(Directory.GetFiles(dir, "*.jsonl", SearchOption.AllDirectories).Select(File.ReadAllText));
        ok(
            "delete: nothing from before is written after it",
            left.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 1,
            left.Length
        );
        Directory.Delete(dir, true);
    }

    private static void OtherDigits(Action<string, bool, object?> ok)
    {
        foreach (var text in new[] { "ward ๑๒ plot ๓ 1", "w1๑ p2", "x: ๑๒.1 y: 3", "(1๑.๒, 3.4)", "p๑ w2" })
            try
            {
                Places.Find(text, text, _ => null);
                ok("places: other digits are no harm", true, null);
            }
            catch (FormatException)
            {
                ok("places: other digits are no harm", false, text);
            }

        ok("places: the usual ones are found", Places.Find("ward 12 plot 3", "", _ => null).Count == 1, null);
    }

    private static void BadTimes(Action<string, bool, object?> ok)
    {
        var good = SavedLine.Write(Said("hello", DateTime.Now));
        var time = good[..good.IndexOf(',')];
        bool Reads(string t) => new SavedLine().Read(Encoding.UTF8.GetBytes(good.Replace(time, "{\"T\":" + t)));
        ok("saved: a line with an impossible time is skipped", Reads("1700000000") && !Reads("99999999999999") && !Reads("-5"), time);
    }

    private static void TwiceTheSameCommand(Action<string, bool, object?> ok)
    {
        var given = new Shared { Buttons = [new BarButton { Line = "/wave" }] };
        (given.From["/tea"], given.From["/TEA"]) = ("Murmur", "Murmur");
        ok("sharing: a command in there twice", Shared.Read(given.Write()) is { From.Count: 1 }, null);
    }
}
