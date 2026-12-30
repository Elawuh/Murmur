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

        Ink.Family = FamilyOf(c);
        Ink.Read = () => Interlocked.Increment(ref changes);
        Main = Make(c, pt, true);
        Small = Make(c, small, false);
        Main.ImFontChanged += (_, now) =>
        {
            Check(now.ImFont);
            Interlocked.Increment(ref changes);
            Interlocked.Increment(ref letters);
        };
    }

    public static bool Fixed(Configuration c) => FamilyOf(c) == GameFontFamily.Axis;

    private static GameFontFamily? FamilyOf(Configuration c) =>
        !c.SmoothFont
        && Svc.Interface.UiBuilder.DefaultFontSpec is SingleFontSpec { FontId: GameFontAndFamilyId { GameFontFamily: var one } }
            ? one
            : null;

    private static IFontHandle Make(Configuration c, float pt, bool main)
    {
        // Whole pixels, except for the game's font, whose sizes are what they are.
        var px = Fixed(c) ? pt * 4 / 3 : MathF.Round(pt * 4 / 3);
        var smooth = c.SmoothFont;
        return Svc.Interface.UiBuilder.FontAtlas.NewDelegateFontHandle(e =>
            e.OnPreBuild(tk =>
            {
                if (!smooth)
                {
                    AddLetters(tk, tk.AddDalamudDefaultFont(px), px, main);
                    return;
                }

                var font = new SingleFontSpec
                {
                    FontId = new DalamudAssetFontAndFamilyId(DalamudAsset.NotoSansCjkMedium),
                    SizePx = px,
                }.AddToBuildToolkit(tk);
                // Dalamud's default font already has the game's symbols.
                tk.AddGameSymbol(new SafeFontConfig { SizePx = px, MergeFont = font });
                AddLetters(tk, font, px, main);
            })
        );
    }

    // Letters that neither font has, from the ones that come with Windows. The first of the files that is there is used.
    public static readonly (string[] Files, ushort[] Range, (string Name, char Letter)[] Samples)[] Extra =
    [
        (
            ["segoeui.ttf", "tahoma.ttf"],
            [
                .. new ushort[] { 0x0100, 0x052F, 0x0531, 0x06FF, 0x10A0, 0x10FF, 0x1D00, 0x1FFF },
                .. new ushort[] { 0x2000, 0x20BF, 0xFB1D, 0xFDFF, 0xFE70, 0xFEFC, 0 },
            ],
            [
                ("Polish", 'ł'),
                ("Turkish", 'ğ'),
                ("Vietnamese", 'ệ'),
                ("Greek", 'ώ'),
                ("Ukrainian", 'ґ'),
                ("Armenian", 'Հ'),
                ("Georgian", 'ქ'),
                ("Hebrew", 'ש'),
                ("Arabic", 'س'),
            ]
        ),
        (
            ["LeelawUI.ttf", "tahoma.ttf"],
            [0x0E01, 0x0E5B, 0x0E81, 0x0EDF, 0x1780, 0x17F9, 0],
            [("Thai", 'ส'), ("Lao", 'ລ'), ("Khmer", 'ខ')]
        ),
        (
            ["Nirmala.ttc", "Nirmala.ttf"],
            [0x0900, 0x0DFF, 0],
            [("Hindi", 'न'), ("Bengali", 'ব'), ("Tamil", 'த'), ("Telugu", 'త'), ("Sinhala", 'ස')]
        ),
        (["mmrtext.ttf"], [0x1000, 0x109F, 0], [("Burmese", 'မ')]),
        (["ebrima.ttf"], [0x1200, 0x137F, 0], [("Amharic", 'ሰ')]),
        (["himalaya.ttf"], [0x0F00, 0x0FFF, 0], [("Tibetan", '༺')]),
        (["seguisym.ttf"], [0x2010, 0x205E, 0x2190, 0x2BFF, 0], [("symbols", '❥')]),
    ];

    // These have thousands of letters each, so they are only loaded once someone writes in them.
    private static readonly (string Name, char Letter, int Face, ushort[] Range)[] Large =
    [
        ("Korean", '한', 3, [0x1100, 0x11FF, 0x3130, 0x318F, 0xAC00, 0xD7A3, 0]),
        ("Chinese", '们', 2, [0x3100, 0x312F, 0x3400, 0x4DBF, 0x4E00, 0x9FFF, 0]),
    ];

    private static readonly HashSet<string> needed = [];

    // True when the fonts have to be made again for this. Only while drawing with the main font.
    public static unsafe bool Need(string text)
    {
        var more = false;
        foreach (var c in text)
        {
            if (c < 0x1100)
                continue;
            foreach (var (name, _, _, range) in Large)
                for (var i = 0; range[i] != 0; i += 2)
                    if (c >= range[i] && c <= range[i + 1] && !needed.Contains(name) && ImGui.GetFont().FindGlyphNoFallback(c) is null)
                        more |= needed.Add(name);
        }

        return more;
    }

    public static string? FileOf(string[] files) =>
        files.Select(f => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), f)).FirstOrDefault(File.Exists);

    private static void AddLetters(IFontAtlasBuildToolkitPreBuild tk, ImFontPtr font, float px, bool main)
    {
        foreach (var (name, _, face, range) in Large)
            if (main && needed.Contains(name))
                tk.AddDalamudAssetFont(
                    DalamudAsset.NotoSansCjkMedium,
                    new SafeFontConfig
                    {
                        SizePx = px,
                        MergeFont = font,
                        FontNo = face,
                        GlyphRanges = range,
                    }
                );

        foreach (var (files, range, samples) in Extra)
            try
            {
                if (FileOf(files) is { } file)
                    tk.AddFontFromFile(
                        file,
                        new SafeFontConfig
                        {
                            SizePx = px,
                            MergeFont = font,
                            GlyphRanges = range,
                        }
                    );
            }
            catch (Exception e)
            {
                Svc.Log.Warning(e, "Could not add the letters for {Names}", string.Join(", ", samples.Select(s => s.Name)));
            }
    }

    private static unsafe void Check(ImFontPtr font)
    {
        var all = Extra
            .SelectMany(e => e.Samples)
            .Concat(Large.Where(l => needed.Contains(l.Name)).Select(l => (l.Name, l.Letter)))
            .ToList();
        var missing = all.Where(s => font.FindGlyphNoFallback(s.Letter) is null).Select(s => s.Name).ToList();
        Svc.Log.Information(
            "Letters of {There} of {All} languages are there. Missing: {Missing}",
            all.Count - missing.Count,
            all.Count,
            missing.Count == 0 ? "none" : string.Join(", ", missing)
        );
    }

    public IFontHandle Icons(int px) => icons.TryGetValue(px, out var h) ? h : NewIcons(px);

    private IFontHandle NewIcons(int px)
    {
        var h = icons[px] = Svc.Interface.UiBuilder.FontAtlas.NewDelegateFontHandle(e =>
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
