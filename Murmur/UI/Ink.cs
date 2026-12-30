using System.Collections.Concurrent;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Utility;
using Lumina.Data.Files;

namespace Murmur.UI;

// Letters in the game's fonts have empty room around them, more on one side than on the other. This knows where in its
// box a letter really is. Other fonts have boxes that fit.
public static class Ink
{
    // Fainter than this can't be seen.
    private const int Seen = 40;

    // As parts of the box, from its top left corner.
    private static readonly Vector4 whole = new(0, 0, 1, 1);

    // A family has several sizes. Two of its letters tell which one this is, whatever size it is drawn at.
    private readonly record struct Cut(GameFontFamily Family, (int, int) H, (int, int) W);

    private static readonly ConcurrentDictionary<Cut, Dictionary<char, Vector4>> fonts = [];

    // The game's font that text is drawn with, if it is one of those.
    public static GameFontFamily? Family;

    public static Action Read = () => { };

    public static Vector4 Of(ImFontPtr font, char c)
    {
        if (Family is not { } family || c is < '!' or >= '\u0250')
            return whole;
        var cut = new Cut(family, Pixels(font, 'H'), Pixels(font, 'W'));
        if (fonts.TryGetValue(cut, out var known))
            return known.GetValueOrDefault(c, whole);
        // Until it has been looked at, the box has to do.
        if (fonts.TryAdd(cut, []))
            Look(() => Learn(cut));
        return fonts[cut].GetValueOrDefault(c, whole);
    }

    public static Action<Action> Look = work => Task.Run(work);

    private static unsafe (int, int) Pixels(ImFontPtr font, char c)
    {
        var g = (ImGuiHelpers.ImFontGlyphReal*)font.FindGlyph(c);
        if (g == null || font.ContainerAtlas.IsNull)
            return default;
        var (w, h) = (font.ContainerAtlas.TexWidth, font.ContainerAtlas.TexHeight);
        return ((int)MathF.Round((g->U1 - g->U0) * w), (int)MathF.Round((g->V1 - g->V0) * h));
    }

    private static void Learn(Cut cut)
    {
        try
        {
            foreach (var size in Enum.GetValues<GameFontFamilyAndSize>())
            {
                if (size == GameFontFamilyAndSize.Undefined || new GameFontStyle(size).Family != cut.Family)
                    continue;
                if (Svc.Data.GetFile(FileOf(size))?.Data is not { } d)
                    continue;
                var all = Glyphs(d).Where(g => g.Letter is >= '!' and < '\u0250' && g is { Width: > 0, Height: > 0 }).ToList();
                if (Has('H', cut.H) && Has('W', cut.W))
                {
                    fonts[cut] = Measure(all);
                    Read();
                    return;
                }

                bool Has(char c, (int, int) box) => all.Exists(g => g.Letter == c && (g.Width, g.Height) == box);
            }

            Svc.Log.Information("No letters of the game look like the ones of {Font}", cut);
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "Could not look at the letters of {Font}", cut);
        }
    }

    // Axis12 is in AXIS_12.fdt, and so on.
    public static string FileOf(GameFontFamilyAndSize size)
    {
        var name = size.ToString();
        var at = name.IndexOfAny([.. "0123456789"]);
        return $"common/font/{name[..at].Replace("Axis", "AXIS")}_{name[at..]}.fdt";
    }

    private static Dictionary<char, Vector4> Measure(List<Glyph> all)
    {
        var found = new Dictionary<char, Vector4>();
        var pages = new Dictionary<int, TexFile?>();
        foreach (var g in all)
        {
            if (!pages.TryGetValue(g.Page, out var page))
                pages[g.Page] = page = Svc.Data.GetFile<TexFile>($"common/font/font{g.Page + 1}.tex");
            if (page is null)
                continue;
            var (across, down) = (new int[g.Width], new int[g.Height]);
            for (var y = 0; y < g.Height; y++)
            for (var x = 0; x < g.Width; x++)
            {
                int a = page.ImageData[((((g.Y + y) * page.Header.Width) + g.X + x) * 4) + g.Colour];
                (across[x], down[y]) = (Math.Max(across[x], a), Math.Max(down[y], a));
            }

            if (Edges(across) is { } h && Edges(down) is { } v)
                found[g.Letter] = new Vector4(h.From / g.Width, v.From / g.Height, h.To / g.Width, v.To / g.Height);
        }

        return found;
    }

    public readonly record struct Glyph(char Letter, int Page, int Colour, int X, int Y, int Width, int Height, int Next, int Down);

    // Each page of letters is one colour of a picture.
    public static IEnumerable<Glyph> Glyphs(byte[] d)
    {
        var head = BitConverter.ToInt32(d, 8);
        var count = BitConverter.ToInt32(d, head + 4);
        for (var i = 0; i < count; i++)
        {
            var o = head + 32 + (i * 16);
            // Written as UTF-8. The letters here have at most two bytes of that.
            var code = BitConverter.ToInt32(d, o);
            if (code is <= 0 or > 0xFFFF)
                continue;
            var letter = code < 0x80 ? code : ((code >> 8) & 0x1F) << 6 | (code & 0x3F);
            int page = BitConverter.ToUInt16(d, o + 6);
            yield return new Glyph(
                (char)letter,
                page / 4,
                (page % 4) switch
                {
                    0 => 2,
                    1 => 1,
                    2 => 0,
                    _ => 3,
                },
                BitConverter.ToUInt16(d, o + 8),
                BitConverter.ToUInt16(d, o + 10),
                d[o + 12],
                d[o + 13],
                (sbyte)d[o + 14],
                (sbyte)d[o + 15]
            );
        }
    }

    // An edge that is half as strong covers half of its pixel.
    private static (float From, float To)? Edges(int[] v)
    {
        var (first, last) = (Array.FindIndex(v, a => a > Seen), Array.FindLastIndex(v, a => a > Seen));
        return first < 0 ? null : (first + 1 - (v[first] / 255f), last + (v[last] / 255f));
    }
}
