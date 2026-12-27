using System.Buffers.Binary;
using System.Globalization;

namespace Murmur.Core;

public readonly record struct ModCost(long Textures, long Models, long Triangles, int Files, long OnDisk = 0)
{
    public static ModCost FromSync(long memory, long triangles, long onDisk) => new(memory, 0, triangles, 0, onDisk);

    public long Memory => Textures + Models;

    public string Details =>
        Memory + Triangles + OnDisk == 0 ? "No mods loaded"
        : Files == 0 ? $"{Size(Memory)} of GPU memory, {Count(Triangles)} triangles\n{Size(OnDisk)} of files"
        : $"{Size(Memory)}: {Size(Textures)} textures, {Size(Models)} models\n{Count(Triangles)} triangles, {Files} {(Files == 1 ? "file" : "files")}";

    public static ModCost operator +(ModCost a, ModCost b) =>
        new(a.Textures + b.Textures, a.Models + b.Models, a.Triangles + b.Triangles, a.Files + b.Files, a.OnDisk + b.OnDisk);

    public static string Size(long bytes)
    {
        var mb = bytes / 1048576d;
        return bytes == 0 ? "0 MB"
            : mb < 1 ? "<1 MB"
            : mb < 999.5 ? mb.ToString("0", CultureInfo.InvariantCulture) + " MB"
            : (mb / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
    }

    public static string Count(long n) =>
        n < 1000 ? n.ToString(CultureInfo.InvariantCulture)
        : n < 999_500 ? (n / 1000d).ToString("0", CultureInfo.InvariantCulture) + "k"
        : (n / 1_000_000d).ToString("0.0", CultureInfo.InvariantCulture) + "M";

    // Bits 4 to 7 of the game's format number are the bits per pixel as a power of two. Types 3 and 6 are made of 4x4 blocks.
    public static long TextureSize(uint format, uint width, uint height, int mips, int layers)
    {
        if (width is 0 or > 16384 || height is 0 or > 16384)
            return 0;
        var bits = 1L << (int)((format >> 4) & 0xF);
        var blocks = format >> 12 is 3 or 6;
        long total = 0;
        for (var i = 0; i < Math.Clamp(mips, 1, 15); i++)
        {
            long w = Math.Max(1, width >> i),
                h = Math.Max(1, height >> i);
            if (blocks)
                (w, h) = ((w + 3) / 4 * 4, (h + 3) / 4 * 4);
            total += w * h * bits / 8;
        }

        return total * Math.Max(1, layers);
    }

    public const int ModelHeader = 68;

    // From the start of a .mdl file: the vertex and index buffer sizes of its three levels of detail.
    public static (long Bytes, long Triangles) ReadModel(ReadOnlySpan<byte> head)
    {
        if (head.Length < ModelHeader)
            return default;
        long bytes = 0;
        for (var at = 40; at < 64; at += 4)
            bytes += BinaryPrimitives.ReadUInt32LittleEndian(head[at..]);
        return (bytes, BinaryPrimitives.ReadUInt32LittleEndian(head[52..]) / 6);
    }

    // Penumbra loads a mod's file under its place on disk, sometimes with a "|...|" in front. The game's own have a game path.
    public static string? FileOnDisk(string loaded)
    {
        if (loaded.StartsWith('|') && loaded.IndexOf('|', 1) is > 0 and var end)
            loaded = loaded[(end + 1)..];
        return loaded.Length > 2 && loaded[1] == ':' && loaded[2] is '/' or '\\' ? loaded : null;
    }
}
