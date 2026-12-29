using System.Globalization;
using Dalamud;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.FontIdentifier;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;

namespace Murmur.UI;

public sealed class Fonts : IDisposable
{
    public static readonly float[] GameSizes = [9.6f, 12, 14, 18, 36];
    private readonly Dictionary<int, IFontHandle> icons = [];

    private static int changes;

    // Goes up when letters may have moved to another place in their texture.
    public static int Changes => Volatile.Read(ref changes);

    private static int letters;

    // Goes up when the text itself may be wider or narrower than before, as when its font has only just loaded.
    public static int Letters => Volatile.Read(ref letters);

    public IFontHandle Main { get; }

    public IFontHandle Small { get; }

    public Fonts(Configuration c)
    {
        var pt = Math.Clamp(c.FontSizePt, 8, 36);
        float small;
        if (Fixed(c))
        {
            pt = GameSizes.MinBy(s => Math.Abs(s - pt));
            small = GameSizes[Math.Max(0, Array.IndexOf(GameSizes, pt) - 1)];
        }
        else
            small = MathF.Round(pt * 4 / 3 * 0.85f) * 0.75f;

        Main = Make(c, pt);
        Small = Make(c, small);
        Main.ImFontChanged += (_, _) =>
        {
            Interlocked.Increment(ref changes);
            Interlocked.Increment(ref letters);
        };
    }

    public static bool Fixed(Configuration c) =>
        !c.SmoothFont
        && Svc.Interface.UiBuilder.DefaultFontSpec
            is SingleFontSpec { FontId: GameFontAndFamilyId { GameFontFamily: GameFontFamily.Axis } };

    private static IFontHandle Make(Configuration c, float pt)
    {
        // Whole pixels, except for the game's font, whose sizes are what they are.
        var px = Fixed(c) ? pt * 4 / 3 : MathF.Round(pt * 4 / 3);
        var smooth = c.SmoothFont;
        return Svc.Interface.UiBuilder.FontAtlas.NewDelegateFontHandle(e =>
            e.OnPreBuild(tk =>
            {
                if (!smooth)
                {
                    AddLetters(tk, tk.AddDalamudDefaultFont(px), px);
                    return;
                }

                var font = new SingleFontSpec
                {
                    FontId = new DalamudAssetFontAndFamilyId(DalamudAsset.NotoSansCjkMedium),
                    SizePx = px,
                }.AddToBuildToolkit(tk);
                // Dalamud's default font already has the game's symbols.
                tk.AddGameSymbol(new SafeFontConfig { SizePx = px, MergeFont = font });
                AddLetters(tk, font, px);
            })
        );
    }

    // Letters that neither font has, from the ones that come with Windows.
    private static void AddLetters(IFontAtlasBuildToolkitPreBuild tk, ImFontPtr font, float px)
    {
        foreach (var language in new[] { "th", "lo", "hy", "ka", "pl", "uk" })
            try
            {
                tk.AttachWindowsDefaultFont(CultureInfo.GetCultureInfo(language), new SafeFontConfig { SizePx = px, MergeFont = font });
            }
            catch (Exception e)
            {
                // Not every computer has them.
                Svc.Log.Information(e, "No letters for {Language}", language);
            }
    }

    public IFontHandle Icons(int px)
    {
        if (icons.TryGetValue(px, out var h))
            return h;
        h = icons[px] = Svc.Interface.UiBuilder.FontAtlas.NewDelegateFontHandle(e =>
            e.OnPreBuild(tk => tk.AddFontAwesomeIconFont(new SafeFontConfig { SizePx = px }))
        );
        h.ImFontChanged += (_, _) => Interlocked.Increment(ref changes);
        return h;
    }

    public void Dispose()
    {
        foreach (var h in icons.Values)
            h.Dispose();
        Main.Dispose();
        Small.Dispose();
    }
}
