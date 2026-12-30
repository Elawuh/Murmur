using System.Buffers.Binary;

namespace Murmur.Store;

// Chat 2 keeps a text in pieces: how many there are, and for each a kind, its length and what is in it (MessagePack).
// No text begins like that, so it can be told apart from one that isn't in pieces.
public static class Packed
{
    private static ReadOnlySpan<byte> Mark => [0x92, 0xCC, 0xFF];

    public static byte[] Open(ReadOnlySpan<byte> packed)
    {
        var b = packed.ToArray();
        return b[..Open(b.AsSpan())];
    }

    // Puts the text together at the front, and says how long it is.
    public static int Open(Span<byte> b)
    {
        if (Count(b, out var at) is not { } count)
            return b.Length;
        return Join(b, at, count, false) is not null ? Join(b, at, count, true)!.Value : Loose(b, at);
    }

    private static int? Count(ReadOnlySpan<byte> b, out int at)
    {
        (var count, at) = b switch
        {
            [>= 0x90 and < 0xA0, ..] => (b[0] & 15, 1),
            [0xDC, 0, _, ..] => (b[2], 3),
            [0xDC, 1 or 2 or 3, _, 0x92, ..] => (BinaryPrimitives.ReadUInt16BigEndian(b[1..]), 3),
            _ => (-1, 0),
        };
        return count < 0 || (count > 0 && (b.Length <= at || b[at] != 0x92)) ? null : count;
    }

    // Nothing if the lengths don't add up.
    private static int? Join(Span<byte> b, int at, int count, bool write)
    {
        var to = 0;
        for (var i = 0; i < count; i++)
        {
            if (at >= b.Length || b[at++] != 0x92 || at >= b.Length)
                return null;
            var kind = b[at++];
            at +=
                kind == 0xCC ? 1
                : kind == 0xCD ? 2
                : kind == 0xCE ? 4
                : 0;
            if (Size(b, ref at) is not { } size || size > b.Length - at)
                return null;
            if (write)
                b.Slice(at, size).CopyTo(b[to..]);
            (at, to) = (at + size, to + size);
        }

        return at == b.Length ? to : null;
    }

    private static int? Size(ReadOnlySpan<byte> b, ref int at)
    {
        if (at >= b.Length)
            return null;
        var wide = b[at++] switch
        {
            0xC0 => 0,
            0xC4 => 1,
            0xC5 => 2,
            0xC6 => 4,
            _ => -1,
        };
        if (wide < 0 || wide > b.Length - at)
            return null;
        var size = 0u;
        for (var i = 0; i < wide; i++)
            size = (size << 8) | b[at++];
        return size > int.MaxValue ? null : (int)size;
    }

    // Murmur used to save these as they were, but with auto-translate words filled in, so that the lengths are wrong.
    private static int Loose(Span<byte> b, int at)
    {
        var to = 0;
        while (at < b.Length)
        {
            if (b[at..].StartsWith(Mark))
            {
                var after = at + Mark.Length;
                if (Size(b, ref after) is not null)
                {
                    at = after;
                    continue;
                }
            }

            b[to++] = b[at++];
        }

        return to;
    }
}
