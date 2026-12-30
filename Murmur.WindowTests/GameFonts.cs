using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.Utility;
using Lumina;
using Lumina.Data.Files;
using Murmur.UI;

// The game's own fonts, put together the way Dalamud does it.
public static unsafe class GameFonts
{
    public static readonly Dictionary<GameFontFamilyAndSize, ImFontPtr> All = [];

    // Before the letters are drawn into their picture. The blank font only gives it its height.
    public static void Add(GameData game, GameFontFamilyAndSize size, string blank, nint range)
    {
        var io = ImGui.GetIO();
        var font = io.Fonts.AddFontFromFileTTF(blank, new GameFontStyle(size).BaseSizePx, null, (ushort*)range);
        foreach (var g in Letters(game, size))
            io.Fonts.AddCustomRectFontGlyph(font, g.Letter, g.Width, g.Height, g.Width + g.Next, new Vector2(0, g.Down));
        All[size] = font;
    }

    // After that.
    public static void Fill(GameData game, int picture, byte[] rgba, int width, int height)
    {
        foreach (var (size, font) in All)
        foreach (var g in Letters(game, size))
        {
            var at = (ImGuiHelpers.ImFontGlyphReal*)font.FindGlyphNoFallback(g.Letter);
            if (at == null || at->TextureIndex != picture)
                continue;
            var page = game.GetFile<TexFile>($"common/font/font{g.Page + 1}.tex")!;
            var (left, top) = ((int)MathF.Round(at->U0 * width), (int)MathF.Round(at->V0 * height));
            for (var y = 0; y < g.Height; y++)
            for (var x = 0; x < g.Width; x++)
            {
                var o = (((top + y) * width) + left + x) * 4;
                rgba.AsSpan(o, 3).Fill(255);
                rgba[o + 3] = page.ImageData[((((g.Y + y) * page.Header.Width) + g.X + x) * 4) + g.Colour];
            }
        }
    }

    private static IEnumerable<Ink.Glyph> Letters(GameData game, GameFontFamilyAndSize size) =>
        Ink.Glyphs(game.GetFile(Ink.FileOf(size))!.Data).Where(g => g is { Letter: >= ' ' and < '\u0250', Width: > 0, Height: > 0 });
}
