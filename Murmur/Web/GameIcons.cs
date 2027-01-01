using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;
using Lumina.Data.Files;

namespace Murmur.Web;

// The small pictures in the game's text, such as jobs, each as a PNG.
public sealed class GameIcons
{
    // All of them are there twice, the second time twice as large and further down.
    private const int LargeFrom = 341;

    private readonly ConcurrentDictionary<uint, byte[]?> made = [],
        statuses = [];
    private readonly Lazy<(TexFile Sheet, byte[] List)?> files = new(() =>
        Svc.Data.GetFile<TexFile>("common/font/fonticon_ps5.tex") is { } sheet && Svc.Data.GetFile("common/font/gfdata.gfd") is { } list
            ? (sheet, list.Data)
            : null
    );

    public byte[]? Of(uint id) => id is 0 or > 1000 ? null : made.GetOrAdd(id, Make);

    // A whole icon, by the number of what it stands for in the list of online states.
    public byte[]? OfStatus(uint status) =>
        status is 0 or > 63
            ? null
            : statuses.GetOrAdd(status, s =>
                UI.IconArt.File(Game.Statuses.Icon(s)) is { } f
                    ? Png(f.ImageData, f.Header.Width, 0, 0, f.Header.Width, f.Header.Height)
                    : null
            );

    private byte[]? Make(uint id)
    {
        if (files.Value is not var (sheet, list))
            return null;
        for (var at = 16; at + 16 <= list.Length; at += 16)
        {
            var one = list.AsSpan(at);
            int Number(ReadOnlySpan<byte> from, int i) => BinaryPrimitives.ReadUInt16LittleEndian(from[i..]);
            if (Number(one, 0) != id)
                continue;
            var (x, y, w, h) = (Number(one, 2) * 2, (Number(one, 4) * 2) + LargeFrom, Number(one, 6) * 2, Number(one, 8) * 2);
            // Some only say which other one they look like.
            if ((w == 0 || h == 0) && Number(one, 12) is > 0 and var other && other != id)
                return Of((uint)other);
            if (w == 0 || h == 0 || x + w > sheet.Header.Width || y + h > sheet.Header.Height)
                return null;
            return Png(sheet.ImageData, sheet.Header.Width, x, y, w, h);
        }

        return null;
    }

    private static byte[] Png(byte[] bgra, int across, int x, int y, int w, int h)
    {
        var rows = new byte[h * (1 + (w * 4))];
        for (var r = 0; r < h; r++)
        for (var c = 0; c < w; c++)
        {
            var (from, to) = ((((y + r) * across) + x + c) * 4, (r * (1 + (w * 4))) + 1 + (c * 4));
            (rows[to], rows[to + 1], rows[to + 2], rows[to + 3]) = (bgra[from + 2], bgra[from + 1], bgra[from], bgra[from + 3]);
        }

        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true))
            z.Write(rows);
        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, w);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), h);
        (head[8], head[9]) = (8, 6);
        Part(png, "IHDR"u8, head);
        Part(png, "IDAT"u8, packed.ToArray());
        Part(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void Part(Stream to, ReadOnlySpan<byte> name, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        to.Write(number);
        to.Write(name);
        to.Write(data);
        var sum = 0xFFFFFFFFu;
        foreach (var b in (byte[])[.. name, .. data])
        {
            sum ^= b;
            for (var i = 0; i < 8; i++)
                sum = (sum >> 1) ^ (0xEDB88320u & (0u - (sum & 1)));
        }

        BinaryPrimitives.WriteUInt32BigEndian(number, ~sum);
        to.Write(number);
    }
}
