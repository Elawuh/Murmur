using System.Buffers;
using System.Globalization;
using System.IO.Compression;

namespace Murmur.Store;

// The file of one day: lines of text, or the same thing as .gz once it is older.
public sealed class SavedDay : IDisposable
{
    public const string Plain = ".jsonl",
        Packed = ".jsonl.gz";

    private byte[] buffer = ArrayPool<byte>.Shared.Rent(1 << 20);

    public int Length { get; private set; }

    public ReadOnlySpan<byte> Bytes => buffer.AsSpan(0, Length);

    public static string Path(string folder, DateTime day, string ending) =>
        System.IO.Path.Combine(folder, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ending);

    // How long the text file of each day is, or -1 where there is only a packed one.
    public static SortedDictionary<DateTime, long> All(string folder)
    {
        var days = new SortedDictionary<DateTime, long>();
        var dir = new DirectoryInfo(folder);
        if (!dir.Exists)
            return days;
        foreach (var f in dir.EnumerateFiles("????-??-??.jsonl*"))
            if (Of(f.Name) is { } day)
                days[day] = f.Name.EndsWith(Plain, StringComparison.Ordinal) ? f.Length : days.GetValueOrDefault(day, -1);
        return days;
    }

    public static DateTime? Of(string file) =>
        file.Length > 10
        && file[10..] is Plain or Packed
        && DateTime.TryParseExact(file[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : null;

    public void Read(string folder, DateTime day)
    {
        // It can be packed right between looking for the one file and opening the other.
        for (var i = 0; i < 3; i++)
        {
            Length = 0;
            var (packed, damaged) = (false, (Exception?)null);
            try
            {
                packed = Add(Path(folder, day, Packed), true);
            }
            catch (InvalidDataException e)
            {
                damaged = e;
            }

            var until = Length;
            var plain = Add(Path(folder, day, Plain), false);
            if (damaged is not null)
                throw damaged;
            // Packed, but the text wasn't removed yet.
            if (packed && plain && buffer.AsSpan(0, until).EndsWith(buffer.AsSpan(until, Length - until)))
                Length = until;
            if (packed || plain)
                return;
        }
    }

    private bool Add(string path, bool packed)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            using var from = packed ? (Stream)new GZipStream(file, CompressionMode.Decompress) : file;
            while (true)
            {
                if (Length == buffer.Length)
                {
                    var more = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                    Bytes.CopyTo(more);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = more;
                }

                var n = from.Read(buffer, Length, buffer.Length - Length);
                if (n == 0)
                    return true;
                Length += n;
            }
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }

    // What was read last becomes the packed file, and the text goes once that has been read back and is the same.
    public void Pack(string folder, DateTime day)
    {
        var (to, temporary) = (Path(folder, day, Packed), Path(folder, day, ".tmp"));
        try
        {
            using (var file = File.Create(temporary))
            {
                using (var gz = new GZipStream(file, CompressionLevel.SmallestSize, true))
                    gz.Write(Bytes);
                file.Flush(true);
            }

            using (var check = new SavedDay())
                if (!check.Add(temporary, true) || !check.Bytes.SequenceEqual(Bytes))
                    throw new InvalidDataException("The packed file isn't the same");
            File.Move(temporary, to, true);
        }
        finally
        {
            File.Delete(temporary);
        }

        File.Delete(Path(folder, day, Plain));
    }

    // Forgets the lines that aren't wanted. What can't be read is not judged, and stays.
    public void Only(Func<SavedLine, bool> wanted)
    {
        var (line, kept, n) = (new SavedLine(), ArrayPool<byte>.Shared.Rent(Length + 1), 0);
        foreach (var bytes in this)
        {
            if (line.Read(bytes) && !wanted(line))
                continue;
            bytes.CopyTo(kept.AsSpan(n));
            n += bytes.Length;
            kept[n++] = (byte)'\n';
        }

        ArrayPool<byte>.Shared.Return(buffer);
        (buffer, Length) = (kept, n);
    }

    // Puts what is left of a day in place of its text file.
    public void Replace(string folder, DateTime day)
    {
        var temporary = Path(folder, day, ".tmp");
        try
        {
            using (var file = File.Create(temporary))
            {
                file.Write(Bytes);
                file.Flush(true);
            }

            using (var check = new SavedDay())
                if (!check.Add(temporary, false) || !check.Bytes.SequenceEqual(Bytes))
                    throw new InvalidDataException("The new file isn't the same");
            File.Move(temporary, Path(folder, day, Plain), true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public Lines GetEnumerator() => new(Bytes);

    public void Dispose()
    {
        ArrayPool<byte>.Shared.Return(buffer);
        buffer = [];
        Length = 0;
    }

    public ref struct Lines(ReadOnlySpan<byte> rest)
    {
        private ReadOnlySpan<byte> rest = rest;

        public ReadOnlySpan<byte> Current { get; private set; }

        public bool MoveNext()
        {
            while (rest.Length > 0)
            {
                var end = rest.IndexOf((byte)'\n');
                Current = (end < 0 ? rest : rest[..end]).TrimEnd((byte)'\r');
                rest = end < 0 ? [] : rest[(end + 1)..];
                if (Current.Length > 0)
                    return true;
            }

            return false;
        }
    }
}
