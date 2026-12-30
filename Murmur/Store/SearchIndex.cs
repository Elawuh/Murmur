using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Dalamud.Game.Text;
using Murmur.Core;

namespace Murmur.Store;

// What was said by whom on each day that is over, in short: enough to know which days can be left out of a search.
// Can always be made again from the days, and a day that isn't in it is simply read.
public static class SearchIndex
{
    // Change the last digit when what is in it changes, or how messages become text.
    private static readonly byte[] Start = "MURIDX03"u8.ToArray();

    private const string Name = "search.idx";

    public static string Path(string folder) => System.IO.Path.Combine(folder, Name);

    public sealed class Found
    {
        // The days it knows, and whether they can have what is looked for.
        public Dictionary<DateTime, bool> Days { get; } = [];
        public HashSet<(string Conv, XivChatType Type)> Kinds { get; } = [];
        public HashSet<(string Name, string World)> People { get; } = [];

        // Who there are tells with, and the last day of each.
        public Dictionary<string, DateTime> Tells { get; } = [];
        public bool Mine { get; set; }

        // Something in it is damaged or out of date.
        public bool Untidy { get; set; }
    }

    public static Found Read(
        string folder,
        IReadOnlyDictionary<DateTime, long> sizes,
        Filter filter,
        bool everyone,
        CancellationToken stop = default
    )
    {
        var found = new Found();
        var strings = new Strings();
        var grams = Grams.Of(filter.Sure);
        foreach (var record in Records(folder, found, stop))
        {
            var r = new Reader(record.Span, strings);
            var (day, size) = (new DateTime(r.Long()), r.Long());
            if (!filter.When.HasDay(day))
                continue;
            if (!sizes.TryGetValue(day, out var now) || (now >= 0 && now != size) || found.Days.ContainsKey(day))
            {
                found.Untidy = true;
                continue;
            }

            var (mentions, mine) = (r.Byte() != 0, r.Byte() != 0);
            var (kind, who) = (false, filter.Who is null || (filter.Who.Me && mine));
            for (var n = r.Int(); n > 0; n--)
            {
                var (conv, type) = (r.String(), (XivChatType)r.Int());
                kind |= filter.Has(conv, type);
                who |= filter.Tell.Length > 0 && conv == filter.Tell;
                if (everyone)
                    found.Kinds.Add((conv, type));
                if (everyone && Convs.IsTell(conv) && day > found.Tells.GetValueOrDefault(conv))
                    found.Tells[conv] = day;
            }

            if (everyone || !who)
                for (var n = r.Int(); n > 0; n--)
                {
                    var (name, world, listed) = (r.String(), r.String(), r.Byte() != 0);
                    who |= filter.Who is { Me: false } p && name == p.Name && world == p.World;
                    if (everyone && listed)
                        found.People.Add((name, world));
                }
            found.Mine |= mine;
            found.Days[day] = kind && who && (mentions || !filter.Mentions) && Grams.MayHave(record.Span[^r.Last()..], grams);
        }

        return found;
    }

    private static IEnumerable<ReadOnlyMemory<byte>> Records(string folder, Found found, CancellationToken stop)
    {
        FileStream file;
        try
        {
            file = new FileStream(Path(folder), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            yield break;
        }

        using var _ = file;
        var buffer = ArrayPool<byte>.Shared.Rent(1 << 16);
        try
        {
            if (file.ReadAtLeast(buffer.AsSpan(0, 8), 8, false) < 8 || !buffer.AsSpan(0, 8).SequenceEqual(Start))
            {
                found.Untidy = true;
                yield break;
            }

            while (!stop.IsCancellationRequested)
            {
                var n = file.ReadAtLeast(buffer.AsSpan(0, 8), 8, false);
                if (n == 0)
                    yield break;
                var (length, sum) = (BitConverter.ToInt32(buffer, 0), BitConverter.ToUInt32(buffer, 4));
                if (n < 8 || length <= 0 || length > file.Length - file.Position)
                {
                    found.Untidy = true;
                    yield break;
                }

                if (buffer.Length < length)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = ArrayPool<byte>.Shared.Rent(length);
                }

                if (file.ReadAtLeast(buffer.AsSpan(0, length), length, false) < length || Sum(buffer.AsSpan(0, length)) != sum)
                {
                    found.Untidy = true;
                    yield break;
                }

                yield return buffer.AsMemory(0, length);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public static void Add(string folder, DateTime day, SavedDay lines)
    {
        var line = new SavedLine();
        var kinds = new HashSet<(string, XivChatType)>();
        var people = new Dictionary<(string, string), bool>();
        var grams = new Grams();
        var (mentions, mine) = (false, false);
        foreach (var bytes in lines)
        {
            if (!line.Read(bytes))
                continue;
            kinds.Add((line.Conv, line.Type));
            mine |= line.Mine;
            mentions |= line.Mention && !Convs.IsTell(line.Conv);
            if (!line.Mine && line.Name.Length > 0)
            {
                CollectionsMarshal.GetValueRefOrAddDefault(people, (line.Name, line.World), out var had) |= !Convs.IsEvents(line.Conv);
                if (!had)
                    grams.Add(line.Name);
            }
            else if (line.Name.Length > 0)
                grams.Add(line.Name);
            grams.Add(line.Text);
        }

        using var to = new MemoryStream();
        using var w = new BinaryWriter(to);
        w.Write(0L);
        w.Write(day.Ticks);
        w.Write((long)lines.Length);
        w.Write(mentions);
        w.Write(mine);
        w.Write(kinds.Count);
        foreach (var (conv, type) in kinds)
        {
            Reader.Write(w, conv);
            w.Write((int)type);
        }

        w.Write(people.Count);
        foreach (var ((name, world), listed) in people)
        {
            Reader.Write(w, name);
            Reader.Write(w, world);
            w.Write(listed);
        }

        var bits = grams.Bits();
        w.Write(bits);
        w.Write(bits.Length);
        var record = to.GetBuffer().AsSpan(0, (int)to.Length);
        BitConverter.TryWriteBytes(record, record.Length - 8);
        BitConverter.TryWriteBytes(record[4..], Sum(record[8..]));

        using var file = new FileStream(Path(folder), FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete, 1);
        if (file.Position == 0)
            file.Write(Start);
        file.Write(record);
    }

    // Without the days that are gone or have changed.
    public static void Tidy(string folder, IReadOnlyDictionary<DateTime, long> sizes)
    {
        var temporary = Path(folder) + ".tmp";
        var had = new HashSet<DateTime>();
        try
        {
            using (var file = File.Create(temporary))
            {
                file.Write(Start);
                var head = new byte[8];
                foreach (var record in Records(folder, new Found(), default))
                {
                    var (day, size) = (new DateTime(BitConverter.ToInt64(record.Span)), BitConverter.ToInt64(record.Span[8..]));
                    if (!sizes.TryGetValue(day, out var now) || (now >= 0 && now != size) || !had.Add(day))
                        continue;
                    BitConverter.TryWriteBytes(head, record.Length);
                    BitConverter.TryWriteBytes(head.AsSpan(4), Sum(record.Span));
                    file.Write(head);
                    file.Write(record.Span);
                }
            }

            File.Move(temporary, Path(folder), true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static uint Sum(ReadOnlySpan<byte> bytes)
    {
        var sum = uint.MaxValue;
        foreach (var n in MemoryMarshal.Cast<byte, ulong>(bytes))
            sum = BitOperations.Crc32C(sum, n);
        foreach (var b in bytes[(bytes.Length & ~7)..])
            sum = BitOperations.Crc32C(sum, b);
        return sum;
    }

    // The same names come back every day, so each is only made once.
    private sealed class Strings
    {
        private readonly HashSet<string> all = [];
        private readonly char[] chars = new char[1024];

        public string Get(ReadOnlySpan<byte> utf8)
        {
            if (utf8.Length > chars.Length)
                return Encoding.UTF8.GetString(utf8);
            var s = chars.AsSpan(0, Encoding.UTF8.GetChars(utf8, chars));
            var known = all.GetAlternateLookup<ReadOnlySpan<char>>();
            if (known.TryGetValue(s, out var had))
                return had;
            var made = s.ToString();
            all.Add(made);
            return made;
        }
    }

    private ref struct Reader(ReadOnlySpan<byte> bytes, Strings strings)
    {
        private readonly ReadOnlySpan<byte> all = bytes;
        private int at;

        public byte Byte() => all[at++];

        public int Int() => BitConverter.ToInt32(all[((at += 4) - 4)..]);

        public long Long() => BitConverter.ToInt64(all[((at += 8) - 8)..]);

        public string String()
        {
            var n = Int();
            return strings.Get(all.Slice((at += n) - n, n));
        }

        // Where the letters begin, counted from the end.
        public readonly int Last() => BitConverter.ToInt32(all[^4..]) + 4;

        public static void Write(BinaryWriter w, string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            w.Write(b.Length);
            w.Write(b);
        }
    }

    // Every two, three and four letters in a row, as a few bits in a field. A word can only have been said on a day that has
    // all of its own. Now and then a day looks as if it does, and is read for nothing.
    private sealed class Grams
    {
        private const int BitsEach = 8;

        private readonly HashSet<uint> all = [];

        public static uint[] Of(IEnumerable<string> words)
        {
            var g = new Grams();
            foreach (var w in words)
                g.Add(w);
            return [.. g.all];
        }

        public void Add(ReadOnlySpan<char> text)
        {
            var (a, b, c) = ('\0', '\0', '\0');
            for (var i = 0; i < text.Length; i++)
            {
                // To a pattern the Kelvin sign is a K as well.
                var d = text[i] == '\u212A' ? 'K' : char.ToUpperInvariant(text[i]);
                if (i > 0)
                    all.Add(Mix('\0', '\0', c, d));
                if (i > 1)
                    all.Add(Mix('\0', b, c, d));
                if (i > 2)
                    all.Add(Mix(a, b, c, d));
                (a, b, c) = (b, c, d);
            }
        }

        private static uint Mix(char a, char b, char c, char d) =>
            (uint)(((((ulong)a << 48) | ((ulong)b << 32) | ((ulong)c << 16) | d) * 0x9E3779B97F4A7C15UL) >> 32);

        public byte[] Bits()
        {
            var bits = new byte[(all.Count * BitsEach / 8) + 1];
            foreach (var g in all)
            {
                var (one, two) = Places(g, bits.Length);
                bits[one >> 3] |= (byte)(1 << (one & 7));
                bits[two >> 3] |= (byte)(1 << (two & 7));
            }

            return bits;
        }

        private static (int One, int Two) Places(uint gram, int bytes)
        {
            var n = (ulong)bytes * 8;
            return ((int)((gram * n) >> 32), (int)((gram * 0x85EBCA77u * n) >> 32));
        }

        public static bool MayHave(ReadOnlySpan<byte> last, uint[] wanted)
        {
            var bits = last[..^4];
            foreach (var g in wanted)
            {
                var (one, two) = Places(g, bits.Length);
                if ((bits[one >> 3] & (1 << (one & 7))) == 0 || (bits[two >> 3] & (1 << (two & 7))) == 0)
                    return false;
            }

            return true;
        }
    }
}
