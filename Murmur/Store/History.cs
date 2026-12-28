using System.Collections.Concurrent;
using System.Text.Json;
using Dalamud.Game.Text;
using Murmur.Core;

namespace Murmur.Store;

public sealed class History : IDisposable
{
    // What a quiet channel keeps when a busy one fills everything else, and how many days back that goes.
    private const int Quiet = 200,
        QuietDays = 7;

    private readonly string root;
    private readonly Action<Exception, string> fail;
    private readonly BlockingCollection<(string File, string Json)> queue = new(4096);
    private readonly Thread writer;
    private volatile bool paused;
    private static readonly string[] Busy = [.. new[] { Convs.Near, Convs.Log, Convs.Alerts, Convs.Battle }.Select(c => $"\"C\":\"{c}\"")];

    private string TextFile => Path.Combine(root, "Chat log.txt");

    public History(string root, Action<Exception, string> fail)
    {
        this.root = root;
        this.fail = fail;
        DeleteText();
        writer = new Thread(Run) { IsBackground = true, Name = "Murmur history" };
        writer.Start();
    }

    private string Folder(string character) =>
        Path.Combine(root, string.Concat(character.Select(c => char.IsLetterOrDigit(c) || c is '@' or '-' or '\'' ? c : '_')));

    public void Add(string character, ChatMessage m)
    {
        if (character.Length == 0 || paused)
            return;
        var line = new Line(
            new DateTimeOffset(m.Time).ToUnixTimeSeconds(),
            (int)m.Type,
            m.Conv,
            m.Name,
            m.World,
            m.Mine,
            Convert.ToBase64String(m.Body),
            m.Rolls,
            m.Mention,
            m.Job
        );
        // If the disk can't keep up, drop the line rather than block the game.
        queue.TryAdd((Path.Combine(Folder(character), m.Time.ToString("yyyy-MM-dd") + ".jsonl"), JsonSerializer.Serialize(line)));
    }

    private void Run()
    {
        foreach (var (file, json) in queue.GetConsumingEnumerable())
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.AppendAllText(file, json + "\n");
            }
            catch (Exception e)
            {
                fail(e, "Could not save chat history");
            }
        }
    }

    // Since when everything was loaded, and whether that is all there is.
    public DateTime LoadedFrom { get; private set; }

    public bool LoadedAll { get; private set; }

    public List<ChatMessage> Load(string character, int max)
    {
        (LoadedFrom, LoadedAll) = (DateTime.Now, Days(character).Count == 0);
        if (max <= 0)
            return [];
        var days = new List<List<ChatMessage>>();
        var (count, files) = (0, 0);
        try
        {
            var dir = Folder(character);
            if (!Directory.Exists(dir))
                return [];
            foreach (var f in Directory.GetFiles(dir, "*.jsonl").OrderDescending())
            {
                if (count >= max && files >= QuietDays)
                    break;
                files++;
                var rest = count >= max;
                var day = Lines(f)
                    .Where(l => !rest || !Busy.Any(b => l.Contains(b, StringComparison.Ordinal)))
                    .Select(Read)
                    .OfType<ChatMessage>()
                    .ToList();
                days.Add(day);
                count += day.Count;
            }
        }
        catch (Exception e)
        {
            fail(e, "Could not read chat history");
        }

        days.Reverse();
        var all = days.SelectMany(d => d).ToList();
        var from = Math.Max(0, all.Count - max);
        if (from < all.Count)
            (LoadedFrom, LoadedAll) = (all[from].Time, from == 0 && files == Days(character).Count);
        var known = all.Skip(from).Select(m => m.Conv).ToHashSet();
        var had = new Dictionary<string, int>();
        var kept = new List<ChatMessage>();
        for (var i = all.Count - 1; i >= 0; i--)
        {
            var conv = all[i].Conv;
            var n = had[conv] = had.GetValueOrDefault(conv) + 1;
            if (i >= from || (n <= Quiet && conv != Convs.Near && !Convs.IsEvents(conv) && (!Convs.IsTell(conv) || known.Contains(conv))))
                kept.Add(all[i]);
        }

        kept.Reverse();
        return kept;
    }

    // The last messages before a moment, oldest first, and whether there may be more. Several can have been said in
    // the same second: "skip" is how many of those are there already.
    public (List<ChatMessage> Found, bool More) Before(
        string character,
        DateTime from,
        int skip,
        IReadOnlyList<string>? convs,
        Func<ChatMessage, bool> wanted,
        int max,
        CancellationToken stop
    )
    {
        var marks = convs?.Select(c => "\"C\":" + JsonSerializer.Serialize(c)).ToList();
        var found = new List<List<ChatMessage>>();
        var count = 0;
        try
        {
            foreach (var d in Days(character).Where(d => d <= from.Date))
            {
                stop.ThrowIfCancellationRequested();
                var day = Lines(Path.Combine(Folder(character), d.ToString("yyyy-MM-dd") + ".jsonl"))
                    .Where(l => marks is null || marks.Exists(m => l.Contains(m, StringComparison.Ordinal)))
                    .Select(Read)
                    .OfType<ChatMessage>()
                    .Where(m => m.Time <= from && wanted(m))
                    .OrderBy(m => m.Time)
                    .ToList();
                var same = day.Count(m => m.Time == from);
                if (same > 0)
                    day = day.Where(m => m.Time < from || same-- > skip).ToList();
                found.Add(day);
                count += day.Count;
                if (count > max)
                    break;
            }
        }
        catch (IOException e)
        {
            fail(e, "Could not read chat history");
        }

        found.Reverse();
        return (found.SelectMany(d => d).TakeLast(max).ToList(), count > max);
    }

    private static IEnumerable<string> Lines(string file)
    {
        using var s = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        while (s.ReadLine() is { } line)
            yield return line;
    }

    private static DateTime? DayOf(string file) =>
        DateTime.TryParseExact(
            Path.GetFileNameWithoutExtension(file),
            "yyyy-MM-dd",
            null,
            System.Globalization.DateTimeStyles.None,
            out var d
        )
            ? d
            : null;

    public List<DateTime> Days(string character)
    {
        try
        {
            var dir = Folder(character);
            if (character.Length > 0 && Directory.Exists(dir))
                return Directory.GetFiles(dir, "????-??-??.jsonl").Select(DayOf).OfType<DateTime>().OrderDescending().ToList();
        }
        catch (Exception e)
        {
            fail(e, "Could not read chat history");
        }

        return [];
    }

    public IEnumerable<List<ChatMessage>> ReadDays(string character, DateTime? day, CancellationToken stop)
    {
        foreach (var d in day is { } one ? [one] : Days(character))
        {
            if (stop.IsCancellationRequested)
                yield break;
            var read = new List<ChatMessage>();
            try
            {
                foreach (var line in Lines(Path.Combine(Folder(character), d.ToString("yyyy-MM-dd") + ".jsonl")))
                {
                    if (stop.IsCancellationRequested)
                        yield break;
                    if (Read(line) is { } m)
                        read.Add(m);
                }
            }
            catch (IOException e)
            {
                fail(e, "Could not read chat history");
            }

            yield return read;
        }
    }

    public string WriteText(IEnumerable<string> lines)
    {
        Directory.CreateDirectory(root);
        File.WriteAllLines(TextFile, lines, new System.Text.UTF8Encoding(true));
        return TextFile;
    }

    private void DeleteText()
    {
        try
        {
            if (File.Exists(TextFile))
                File.Delete(TextFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            fail(e, "Could not remove the text copy of the chat log");
        }
    }

    private static ChatMessage? Read(string line)
    {
        try
        {
            var l = JsonSerializer.Deserialize<Line>(line);
            if (l is null)
                return null;
            var body = Convert.FromBase64String(l.B);
            return new ChatMessage
            {
                Time = DateTimeOffset.FromUnixTimeSeconds(l.T).LocalDateTime,
                Type = (XivChatType)l.K,
                Conv = l.C,
                Name = l.N,
                World = l.W,
                Mine = l.M,
                Body = body,
                Text = Text.MessageText.Plain(body),
                Rolls = l.R,
                Mention = l.H,
                Job = l.J,
                Old = true,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Prune(int days)
    {
        if (days <= 0)
            return;
        try
        {
            if (!Directory.Exists(root))
                return;
            var cut = DateTime.Now.Date.AddDays(-days);
            foreach (var f in Directory.GetFiles(root, "????-??-??.jsonl", SearchOption.AllDirectories))
                if (
                    DateTime.TryParseExact(
                        Path.GetFileNameWithoutExtension(f),
                        "yyyy-MM-dd",
                        null,
                        System.Globalization.DateTimeStyles.None,
                        out var d
                    )
                    && d < cut
                )
                    File.Delete(f);
        }
        catch (Exception e)
        {
            fail(e, "Could not tidy chat history");
        }
    }

    public void DeleteAll()
    {
        paused = true;
        try
        {
            while (queue.TryTake(out _)) { }
            DeleteText();
            if (!Directory.Exists(root))
                return;
            // Only files this class writes, never anything else that may be in the folder.
            foreach (var f in Directory.GetFiles(root, "????-??-??.jsonl", SearchOption.AllDirectories))
                File.Delete(f);
        }
        catch (Exception e)
        {
            fail(e, "Could not delete chat history");
        }
        finally
        {
            paused = false;
        }
    }

    public void Dispose()
    {
        queue.CompleteAdding();
        writer.Join(1500);
        queue.Dispose();
    }

    private sealed record Line(long T, int K, string C, string N, string W, bool M, string B, int[]? R, bool H, byte J = 0);
}
