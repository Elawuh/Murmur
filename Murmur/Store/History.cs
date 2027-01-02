using System.Collections.Concurrent;
using Murmur.Core;

namespace Murmur.Store;

public sealed class History : IDisposable
{
    // What a quiet channel keeps when a busy one fills everything else, and how many days back that goes.
    private const int Quiet = 200,
        QuietDays = 7;

    // After this long a day is packed. Until then it is read at every login.
    public const int PackAfter = QuietDays + 1;

    private readonly string root;
    private readonly Action<Exception, string> fail;
    private readonly BlockingCollection<(string File, string Json, int Round)> queue = new(4096);
    private readonly Thread writer;
    private readonly Lock gate = new(),
        stars = new();

    // How often something couldn't be tidied. Another program can have the file open for a moment.
    private const int Tries = 3;

    private readonly Dictionary<string, int> failed = [];
    private volatile bool paused;

    // Goes up when everything is deleted. A line from before that isn't written any more.
    private volatile int round;
    private DateTime tidied;

    // Everything before these goes, for tells and for the rest.
    private DateTime tellsFrom,
        restFrom;
    private static readonly string[] Busy = [Convs.Near, Convs.Log, Convs.Alerts, Convs.Battle];

    private string TextFile => Path.Combine(root, "Chat log.txt");

    public History(string root, Action<Exception, string> fail)
    {
        this.root = root;
        this.fail = fail;
        DeleteText();
        CorrectYears();
        writer = new Thread(Run)
        {
            IsBackground = true,
            Name = "Murmur history",
            Priority = ThreadPriority.BelowNormal,
        };
        writer.Start();
    }

    public void Failed(Exception e, string what) => fail(e, what);

    private string Folder(string character) =>
        Path.Combine(root, string.Concat(character.Select(c => char.IsLetterOrDigit(c) || c is '@' or '-' or '\'' ? c : '_')));

    public void Add(string character, ChatMessage m)
    {
        if (character.Length == 0 || paused)
            return;
        // If the disk can't keep up, drop the line rather than block the game.
        queue.TryAdd((SavedDay.Path(Folder(character), m.Time, SavedDay.Plain), SavedLine.Write(m), round));
    }

    private void Run()
    {
        // Older days wait until the game has started, and are done one at a time.
        var next = Environment.TickCount64 + 20_000;
        while (!queue.IsCompleted)
        {
            try
            {
                if (queue.TryTake(out var line, (int)Math.Max(0, next - Environment.TickCount64)))
                    Write(line.File, line.Json, line.Round);
                else if (!queue.IsAddingCompleted)
                    next = Environment.TickCount64 + (TidyOne() ? 250 : 600_000);
            }
            catch (Exception e)
            {
                // Out of here it would close the game.
                next = Environment.TickCount64 + 600_000;
                fail(e, "Could not tidy chat history");
            }
        }
    }

    // How long closing waits for what is still being written.
    public static TimeSpan Patience = TimeSpan.FromSeconds(1.5);

    private void Write(string file, string json, int from)
    {
        for (var i = 1; ; i++)
        {
            try
            {
                lock (gate)
                {
                    if (from != round)
                        return;
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.AppendAllText(file, json + "\n");
                }

                return;
            }
            catch (IOException) when (i < 5)
            {
                // A virus scanner or a backup can be reading it.
                Thread.Sleep(50 * i);
            }
            catch (Exception e)
            {
                fail(e, "Could not save chat history");
                return;
            }
        }
    }

    // One day that is over goes into the index, or is packed if it is old enough. False when there is nothing left to do.
    public bool TidyOne()
    {
        lock (gate)
        {
            if (paused || !Directory.Exists(root) || tidied == DateTime.Today)
                return false;
            using var only = Alone();
            if (only is null)
                return false;
            foreach (var folder in Directory.GetDirectories(root))
                if (!Leave(folder) && TidyOne(folder))
                    return true;

            failed.Clear();
            tidied = DateTime.Today;
            return false;
        }
    }

    // Two games on one computer share these files, and only one of them can tidy at a time. The other tries again later.
    private FileStream? Alone()
    {
        try
        {
            var file = Path.Combine(root, "tidying");
            return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private bool Leave(string what) => failed.GetValueOrDefault(what) >= Tries;

    private bool TidyOne(string folder)
    {
        // What keeps going wrong is left alone until tomorrow.
        var at = folder;
        try
        {
            return TidyOne(folder, ref at);
        }
        catch (Exception e)
        {
            failed[at] = failed.GetValueOrDefault(at) + 1;
            if (Leave(at))
                fail(e, "Could not tidy chat history");
            return true;
        }
    }

    private bool TidyOne(string folder, ref string at)
    {
        RemoveUnfinished(folder);
        var days = SavedDay.All(folder);
        // On days in between, only the tells or only the rest are kept.
        var (from, until, tells) = tellsFrom < restFrom ? (tellsFrom, restFrom, true) : (restFrom, tellsFrom, false);
        var over = new Filter { Kinds = (conv, _) => Convs.IsTell(conv) != tells };
        var index = SearchIndex.Read(folder, days, over, false);
        if (index.Untidy)
        {
            SearchIndex.Tidy(folder, days);
            return true;
        }

        foreach (var (day, size) in days.Reverse().Where(d => d.Key < DateTime.Today))
        {
            var (known, pack) = (index.Days.ContainsKey(day), size >= 0 && day <= DateTime.Today.AddDays(-PackAfter));
            var trim = day >= from && day < until && index.Days.GetValueOrDefault(day);
            at = SavedDay.Path(folder, day, SavedDay.Plain);
            if ((known && !pack && !trim) || Leave(at))
                continue;
            using var lines = new SavedDay();
            lines.Read(folder, day);
            if (trim)
            {
                Trim(folder, day, lines, days, tells);
                return true;
            }

            if (lines.Length == 0)
                failed[at] = Tries;
            else
            {
                if (!known)
                    SearchIndex.Add(folder, day, lines);
                if (pack)
                    lines.Pack(folder, day);
            }

            return true;
        }

        return false;
    }

    private static void Trim(string folder, DateTime day, SavedDay lines, SortedDictionary<DateTime, long> days, bool tells)
    {
        var (plain, packed) = (SavedDay.Path(folder, day, SavedDay.Plain), SavedDay.Path(folder, day, SavedDay.Packed));
        if (File.Exists(plain) && File.Exists(packed))
        {
            // The game closed while it was being packed. That comes first.
            lines.Pack(folder, day);
            return;
        }

        // Out of the index before anything changes, so that it can never know more than there is.
        SearchIndex.Tidy(folder, days.Where(d => d.Key != day).ToDictionary());
        lines.Only(l => Convs.IsTell(l.Conv) == tells);
        if (lines.Length == 0)
        {
            File.Delete(plain);
            File.Delete(packed);
        }
        else if (File.Exists(plain))
            lines.Replace(folder, day);
        else
            lines.Pack(folder, day);
    }

    // Since when everything was loaded, and whether that is all there is.
    public DateTime LoadedFrom { get; private set; }

    public bool LoadedAll { get; private set; }

    // Tells from before those only come along when they still have a tab.
    public List<ChatMessage> Load(string character, int max, Func<string, bool>? open = null)
    {
        (LoadedFrom, LoadedAll) = (DateTime.Now, Days(character).Count == 0);
        if (max <= 0)
            return [];
        var days = new List<List<ChatMessage>>();
        var (count, files) = (0, 0);
        var (everything, quiet) = (new Filter(), new Filter { Kinds = (conv, _) => !Busy.Contains(conv) });
        try
        {
            foreach (var d in Days(character))
            {
                if (count >= max && files >= QuietDays)
                    break;
                files++;
                var day = Read(character, d, count >= max ? quiet : everything);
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
            if (
                i >= from
                || (
                    n <= Quiet
                    && conv != Convs.Near
                    && !Convs.IsEvents(conv)
                    && (!Convs.IsTell(conv) || known.Contains(conv) || open?.Invoke(conv) == true)
                )
            )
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
        Filter filter,
        Func<ChatMessage, bool> wanted,
        int max,
        CancellationToken stop
    )
    {
        var found = new List<List<ChatMessage>>();
        var count = 0;
        try
        {
            Dictionary<DateTime, bool>? known = null;
            foreach (var d in Days(character).Where(d => d <= from.Date))
            {
                stop.ThrowIfCancellationRequested();
                // Usually it was in the last few days, and then the index isn't needed.
                if (d < from.Date.AddDays(-2) && !(known ??= Index(character, filter, false, stop).Days).GetValueOrDefault(d, true))
                    continue;
                var day = Read(character, d, filter).Where(m => m.Time <= from && wanted(m)).OrderBy(m => m.Time).ToList();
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

    public List<ChatMessage> Read(string character, DateTime day, Filter filter, Action<SavedLine>? each = null)
    {
        var found = new List<ChatMessage>();
        var line = new SavedLine();
        using var lines = new SavedDay();
        try
        {
            lines.Read(Folder(character), day);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // What was read before that is still good.
            fail(e, "Could not read all of a day in the chat history");
        }

        foreach (var bytes in lines)
        {
            if (!line.Read(bytes))
                continue;
            each?.Invoke(line);
            if (filter.Has(line))
                found.Add(line.Message());
        }

        return found;
    }

    public SearchIndex.Found Index(string character, Filter filter, bool everyone, CancellationToken stop)
    {
        try
        {
            return SearchIndex.Read(Folder(character), SavedDay.All(Folder(character)), filter, everyone, stop);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Then every day is read.
            fail(e, "Could not read the index of the chat history");
            return new SearchIndex.Found();
        }
    }

    // Everyone there are saved tells with, and when the last was. For days in the index that is only the day.
    public Dictionary<string, DateTime> Tells(string character, CancellationToken stop)
    {
        var index = Index(character, new Filter(), true, stop);
        var tells = new Filter { Kinds = (conv, _) => Convs.IsTell(conv) };
        foreach (var day in Days(character).Where(d => !index.Days.ContainsKey(d)))
        {
            stop.ThrowIfCancellationRequested();
            foreach (var m in Read(character, day, tells))
                if (m.Time > index.Tells.GetValueOrDefault(m.Conv))
                    index.Tells[m.Conv] = m.Time;
        }

        return index.Tells;
    }

    public List<DateTime> Days(string character)
    {
        try
        {
            if (character.Length > 0)
                return [.. SavedDay.All(Folder(character)).Keys.Reverse()];
        }
        catch (Exception e)
        {
            fail(e, "Could not read chat history");
        }

        return [];
    }

    private const string StarFile = "starred.jsonl";

    public List<ChatMessage> Starred(string character, Filter filter, Action<SavedLine>? each = null)
    {
        var found = new List<ChatMessage>();
        var line = new SavedLine();
        try
        {
            lock (stars)
            {
                var file = Path.Combine(Folder(character), StarFile);
                if (!File.Exists(file))
                    return found;
                foreach (var l in File.ReadLines(file))
                {
                    if (!line.Read(System.Text.Encoding.UTF8.GetBytes(l)))
                        continue;
                    each?.Invoke(line);
                    if (filter.Has(line))
                        found.Add(line.Message());
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            fail(e, "Could not read the starred messages");
        }

        return found;
    }

    public void KeepStarred(string character, IReadOnlyList<ChatMessage> messages)
    {
        lock (stars)
        {
            var file = Path.Combine(Folder(character), StarFile);
            if (messages.Count == 0)
            {
                File.Delete(file);
                return;
            }

            Directory.CreateDirectory(Folder(character));
            File.WriteAllLines(file + ".tmp", messages.Select(SavedLine.Write));
            File.Move(file + ".tmp", file, true);
        }
    }

    // The first message there is, or now.
    public DateTime Since(string character) =>
        Days(character) is [.., var first] && Read(character, first, new Filter()) is { Count: > 0 } day
            ? day.Min(m => m.Time)
            : DateTime.Now;

    // Puts messages from one day in front of what there is of it.
    public bool Import(string character, IReadOnlyList<ChatMessage> messages)
    {
        var (folder, day) = (Folder(character), messages[0].Time.Date);
        var (file, temporary) = (SavedDay.Path(folder, day, SavedDay.Plain), SavedDay.Path(folder, day, ".tmp"));
        lock (gate)
        {
            if (paused || File.Exists(SavedDay.Path(folder, day, SavedDay.Packed)))
                return false;
            Directory.CreateDirectory(folder);
            using (var to = File.Create(temporary))
            {
                foreach (var m in messages)
                    to.Write(System.Text.Encoding.UTF8.GetBytes(SavedLine.Write(m) + "\n"));
                if (File.Exists(file))
                    using (var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        from.CopyTo(to);
                to.Flush(true);
            }

            File.Move(temporary, file, true);
            // There is something to tidy again, and more to load.
            tidied = default;
            LoadedAll = false;
            return true;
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

    // Where Windows counts the years from another one, days used to be saved under a year like 2569.
    private void CorrectYears()
    {
        try
        {
            if (!Directory.Exists(root))
                return;
            foreach (var file in Saved())
            {
                var name = Path.GetFileName(file);
                if (!int.TryParse(name.AsSpan(0, 4), out var year) || (year >= 2010 && year <= DateTime.Today.Year + 1))
                    continue;
                if (FirstTime(file) is not { } day)
                    continue;
                var right = SavedDay.Path(Path.GetDirectoryName(file)!, day, name[10..]);
                if (!File.Exists(right))
                    File.Move(file, right);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            fail(e, "Could not correct the dates of the chat history");
        }
    }

    private static DateTime? FirstTime(string file)
    {
        using var saved = File.OpenRead(file);
        using var from = file.EndsWith(SavedDay.Packed, StringComparison.Ordinal)
            ? (Stream)new System.IO.Compression.GZipStream(saved, System.IO.Compression.CompressionMode.Decompress)
            : saved;
        using var lines = new StreamReader(from);
        var line = new SavedLine();
        return lines.ReadLine() is { } first && line.Read(System.Text.Encoding.UTF8.GetBytes(first)) ? line.Time : null;
    }

    // 0 is forever. Days of which only a part goes are done later, along with the rest of the tidying.
    public void Prune(int days, int tellDays)
    {
        try
        {
            lock (gate)
            {
                (restFrom, tellsFrom) = (From(days), From(tellDays));
                tidied = default;
            }

            var cut = restFrom < tellsFrom ? restFrom : tellsFrom;
            if (cut == default || !Directory.Exists(root))
                return;
            lock (gate)
                foreach (var f in Saved().Where(f => SavedDay.Of(Path.GetFileName(f)) is { } d && d < cut))
                    File.Delete(f);
        }
        catch (Exception e)
        {
            fail(e, "Could not tidy chat history");
        }
    }

    public static DateTime From(int days) => days > 0 ? DateTime.Today.AddDays(-days) : default;

    // From when the game closed halfway through.
    private static void RemoveUnfinished(string folder)
    {
        foreach (var f in Directory.GetFiles(folder, "????-??-??.tmp"))
            File.Delete(f);
        File.Delete(SearchIndex.Path(folder) + ".tmp");
    }

    // Only files this class writes, never anything else that may be in the folder.
    private List<string> Saved() => [.. Directory.GetFiles(root, "????-??-??.jsonl*", SearchOption.AllDirectories)];

    public void DeleteAll()
    {
        paused = true;
        try
        {
            while (queue.TryTake(out _)) { }
            lock (gate)
            {
                round++;
                DeleteText();
                if (!Directory.Exists(root))
                    return;
                foreach (var f in Saved().Where(f => SavedDay.Of(Path.GetFileName(f)) is not null))
                    File.Delete(f);
                foreach (var folder in Directory.GetDirectories(root))
                {
                    File.Delete(SearchIndex.Path(folder));
                    lock (stars)
                        File.Delete(Path.Combine(folder, StarFile));
                    RemoveUnfinished(folder);
                }
            }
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
        // While it is still busy it needs these.
        if (writer.Join(Patience))
            queue.Dispose();
    }
}
