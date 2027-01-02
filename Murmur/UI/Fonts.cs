using Dalamud;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.FontIdentifier;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Murmur.Text;

namespace Murmur.UI;

public sealed class Fonts : IDisposable
{
    public static readonly float[] GameSizes = [9.6f, 12, 14, 18, 36];
    private readonly Dictionary<int, IFontHandle> icons = [];

    // Apart from the icons, so that a new size of those doesn't load all the letters again.
    private readonly IFontAtlas atlas = Svc.Interface.UiBuilder.CreateFontAtlas(FontAtlasAutoRebuildMode.Async);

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

        builtFrom = Environment.TickCount64;
        Ink.Family = FamilyOf(c);
        Ink.Read = () => Interlocked.Increment(ref changes);
        Main = Make(atlas, c, pt, true);
        Small = Make(Svc.Interface.UiBuilder.FontAtlas, c, small, false);
        Small.ImFontChanged += (_, _) => Interlocked.Increment(ref changes);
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

    private static IFontHandle Make(IFontAtlas atlas, Configuration c, float pt, bool main)
    {
        // Whole pixels, except for the game's font, whose sizes are what they are.
        var px = Fixed(c) ? pt * 4 / 3 : MathF.Round(pt * 4 / 3);
        var smooth = c.SmoothFont;
        var comic = smooth && c.ComicSans ? ComicSans : null;
        return atlas.NewDelegateFontHandle(e =>
            e.OnPreBuild(tk =>
            {
                if (!smooth)
                {
                    AddLetters(tk, tk.AddDalamudDefaultFont(px), px, main);
                    return;
                }

                var noto = new SingleFontSpec { FontId = new DalamudAssetFontAndFamilyId(DalamudAsset.NotoSansCjkMedium), SizePx = px };
                ImFontPtr font;
                if (comic is null)
                    font = noto.AddToBuildToolkit(tk);
                else
                {
                    font = tk.AddFontFromFile(comic, new SafeFontConfig { SizePx = px, GlyphRanges = ComicLetters });
                    noto.AddToBuildToolkit(tk, font);
                }

                // Dalamud's default font already has the game's symbols.
                tk.AddGameSymbol(new SafeFontConfig { SizePx = px, MergeFont = font });
                AddLetters(tk, font, px, main);
            })
        );
    }

    public static readonly ushort[] ComicLetters = [0x0020, 0x017F, 0x0370, 0x052F, 0x2010, 0x2026, 0x20AC, 0x20AC, 0];

    // Null where it isn't installed.
    public static string? ComicSans { get; } = FileOf(["comic.ttf"]);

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

    // These have thousands of letters each. The common ones are loaded once someone writes in them, the rest one by one.
    private static readonly (string Name, char Letter, int Face, Lazy<ushort[]> Range)[] Large =
    [
        ("Korean", '한', 3, CommonLetters.Korean),
        ("Chinese", '们', 2, CommonLetters.Simplified),
        ("Traditional Chinese", '們', 3, CommonLetters.Traditional),
    ];

    // Read while the fonts are built, which is on another thread.
    private static volatile string[] needed = [];
    private static volatile char[] rare = [];

    private bool outdated;
    private Task? building;
    private long builtFrom;

    public static string[] Needed => needed;

    // From the last time, so that they are there from the start.
    public static void Expect(IEnumerable<string> names) =>
        needed = [.. Large.Select(l => l.Name).Where(n => names.Contains(n) || needed.Contains(n))];

    // Only while drawing with the main font. True when it is a language that wasn't needed before.
    public unsafe bool Need(string text)
    {
        var more = false;
        foreach (var c in text)
        {
            if (!CommonLetters.IsOne(c) || rare.Contains(c) || ImGui.GetFont().FindGlyphNoFallback(c) is not null)
                continue;
            var of = Large.FirstOrDefault(l => CommonLetters.Has(l.Range.Value, c)).Name;
            if (of is not null && needed.Contains(of))
                continue;
            if (of is null)
                rare = [.. rare.Append(c).Order()];
            else
                needed = [.. needed, of];
            outdated = true;
            more |= of is not null;
        }

        return more;
    }

    // The letters there are stay in use until the new ones are ready.
    public void Update()
    {
        if (!outdated || !Main.Available || building is { IsCompleted: false })
            return;
        outdated = false;
        builtFrom = Environment.TickCount64;
        building = atlas.BuildFontsAsync();
        building.ContinueWith(t => Svc.Log.Warning(t.Exception, "Could not load more letters"), TaskContinuationOptions.OnlyOnFaulted);
    }

    public static string? FileOf(string[] files) =>
        files.Select(f => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), f)).FirstOrDefault(File.Exists);

    private static void AddLetters(IFontAtlasBuildToolkitPreBuild tk, ImFontPtr font, float px, bool main)
    {
        void Add(int face, ushort[] range) =>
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

        if (main)
        {
            foreach (var (name, _, face, range) in Large)
                if (needed.Contains(name))
                    Add(face, range.Value);
            if (rare is { Length: > 0 } some)
                Add(2, CommonLetters.Ranges(some));
        }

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

    private unsafe void Check(ImFontPtr font)
    {
        var all = Extra
            .SelectMany(e => e.Samples)
            .Concat(Large.Where(l => needed.Contains(l.Name)).Select(l => (l.Name, l.Letter)))
            .ToList();
        var missing = all.Where(s => font.FindGlyphNoFallback(s.Letter) is null).Select(s => s.Name).ToList();
        Svc.Log.Information(
            "Letters of {There} of {All} languages are there. Missing: {Missing}. {Rare} rare ones, took {Took} ms",
            all.Count - missing.Count,
            all.Count,
            missing.Count == 0 ? "none" : string.Join(", ", missing),
            rare.Length,
            Environment.TickCount64 - builtFrom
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
        atlas.Dispose();
        Interlocked.Increment(ref changes);
    }
}
