using Lumina.Data.Files;

namespace Murmur.UI;

// One of the game's icons without the empty room around it, made small. Each pixel is what was there on average, as an icon
// that is only squeezed gets ragged.
public static class IconArt
{
    public static byte[]? Load(uint icon, int px)
    {
        if (icon == 0 || File(icon) is not { } f)
            return null;
        var (wide, tall, from) = ((int)f.Header.Width, (int)f.Header.Height, f.ImageData);
        var (left, top, right, low) = (wide, tall, 0, 0);
        for (var y = 0; y < tall; y++)
        for (var x = 0; x < wide; x++)
        {
            if (from[(((y * wide) + x) * 4) + 3] < 40)
                continue;
            (left, top) = (Math.Min(left, x), Math.Min(top, y));
            (right, low) = (Math.Max(right, x + 1), Math.Max(low, y + 1));
        }

        if (right <= left)
            return null;
        var side = (double)Math.Max(right - left, low - top);
        var (x0, y0, step) = ((left + right - side) / 2, (top + low - side) / 2, side / px);
        var to = new byte[px * px * 4];
        for (var y = 0; y < px; y++)
        for (var x = 0; x < px; x++)
            Average(x0 + (x * step), y0 + (y * step), to.AsSpan(((y * px) + x) * 4, 4));
        return to;

        void Average(double x, double y, Span<byte> into)
        {
            Span<double> sum = stackalloc double[4];
            for (var v = (int)Math.Floor(y); v < y + step; v++)
            for (var u = (int)Math.Floor(x); u < x + step; u++)
            {
                if (u < 0 || v < 0 || u >= wide || v >= tall)
                    continue;
                var share = (Math.Min(u + 1, x + step) - Math.Max(u, x)) * (Math.Min(v + 1, y + step) - Math.Max(v, y));
                var one = from.AsSpan(((v * wide) + u) * 4, 4);
                var seen = share * one[3];
                for (var i = 0; i < 3; i++)
                    sum[i] += one[i] * seen;
                sum[3] += seen;
            }

            if (sum[3] <= 0)
                return;
            for (var i = 0; i < 3; i++)
                into[i] = (byte)Math.Round(sum[i] / sum[3]);
            into[3] = (byte)Math.Round(sum[3] / (step * step));
        }
    }

    public static TexFile? File(uint icon)
    {
        var path = $"ui/icon/{icon / 1000 * 1000:D6}/{icon:D6}";
        return Svc.Data.GetFile<TexFile>(path + "_hr1.tex") ?? Svc.Data.GetFile<TexFile>(path + ".tex");
    }
}
