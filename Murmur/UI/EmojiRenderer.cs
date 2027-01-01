using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Murmur.Core;
using Murmur.Game;
using Murmur.Text;

namespace Murmur.UI;

public sealed class EmojiRenderer : IDisposable
{
    private const int PerFrame = 16;
    public const string FriendMark = "\uF8F0",
        SyncMark = "\uF8F1",
        WorldMark = "\uF8F2",
        LightlessMark = "\uF8F3",
        BothSyncsMark = "\uF8F4",
        CompanyMark = "\uF8F5",
        TranslatedMark = "\uF8F6",
        SilentMark = "\uF8F7";

    // One for each of the game's online states.
    public const char FirstStatus = '\uF7C0',
        LastStatus = '\uF7FF';
    public const char FirstPlugin = '\uF700',
        LastPlugin = '\uF7BF';
    public const float BigLine = 2.4f;

    public uint FriendColour,
        CompanyColour,
        SyncColour,
        LightlessColour;
    public Func<PluginIcon, Vector2, float, float, bool> DrawPlugin = (_, _, _, _) => true;
    private readonly List<PluginIcon> plugins = [];
    public Func<int, byte[], IDalamudTextureWrap> MakeTexture = (px, bytes) =>
        Svc.Textures.CreateFromRaw(RawImageSpecification.Bgra32(px, px), bytes, "Murmur emoji");
    private readonly Dictionary<(string File, int Size), IDalamudTextureWrap?> cache = [];
    private readonly SeStringReplacementEntity.GetEntityDelegate getEntity,
        getEntityOn;
    private readonly string folder;
    private EmojiRaster? raster;
    private bool broken;
    private int frame,
        made;
    public uint OnColour;
    private readonly List<(Vector2 At, float Font, uint Colour)> bars = [];
    private readonly HashSet<ImTextureID> own = [];

    // Goes up when a picture could not be drawn because it isn't loaded yet.
    public int Misses { get; private set; }

    // Emoji stay loaded until the plugin stops.
    public bool Owns(ImTextureID texture) => own.Contains(texture);

    public Func<IDalamudTextureWrap?> Sheet = () => Svc.Textures.GetFromGame("common/font/fonticon_ps5.tex").GetWrapOrDefault();
    private Vector2? corner;

    public SeStringReplacementEntity.GetEntityDelegate Entities => getEntity;

    public SeStringReplacementEntity.GetEntityDelegate EntitiesOn => getEntityOn;

    public EmojiRenderer(string folder)
    {
        this.folder = folder;
        getEntity = (scoped in SeStringDrawState s, int at) => GetEntity(s, at, false);
        getEntityOn = (scoped in SeStringDrawState s, int at) => GetEntity(s, at, true);
    }

    // Whether a message has anything in it that is drawn as a picture. The marks above and the bars all start with 0xEF.
    public static bool Any(ReadOnlySpan<byte> text)
    {
        for (var i = 0; i < text.Length; i++)
            if (text[i] == 0xEF || Emoji.Match(text[i..], out _) > 0)
                return true;
        return false;
    }

    public string MarkOf(PluginIcon p)
    {
        var at = plugins.IndexOf(p);
        if (at < 0)
        {
            at = plugins.Count;
            plugins.Add(p);
        }

        return FirstPlugin + at > LastPlugin ? "" : ((char)(FirstPlugin + at)).ToString();
    }

    public PluginIcon? PluginOf(int mark) => mark >= 0 && mark < plugins.Count ? plugins[mark] : null;

    // An emoji by its file name, or any other picture by its whole path without ".png".
    public IDalamudTextureWrap? Get(string file, float size)
    {
        var px = Math.Clamp((int)size, 8, 72);
        if (cache.TryGetValue((file, px), out var t))
            return t;
        if (broken)
            return null;
        if (ImGui.GetFrameCount() is var f && f != frame)
            (frame, made) = (f, 0);
        if (++made > PerFrame)
            return null;
        try
        {
            raster ??= new EmojiRaster();
        }
        catch (Exception e)
        {
            broken = true;
            Svc.Log.Error(e, "Emoji pictures can't be read on this PC, so emoji stay as text");
            return null;
        }

        try
        {
            t = MakeTexture(px, raster.Load(Path.Combine(folder, file + ".png"), px));
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "Could not load picture {File}", file);
        }
        if (t is not null)
            own.Add(t.Handle);
        return cache[(file, px)] = t;
    }

    // None of these may call SetCurrentChannel. The state they get can't be changed, so the call works on a copy: the
    // drawer would not know that its layer changed, and when an emoji comes first in a line it then drops everything
    // that was drawn before it.
    private SeStringReplacementEntity GetEntity(scoped in SeStringDrawState state, int at, bool on)
    {
        if (state.Span[at] == 0xEF)
        {
            var rest = state.Span[at..];
            if (rest.StartsWith("\uF8F0"u8))
                return Mark(state, (centre, px, alpha) =>
                    UI.Draw.Icon(FontAwesomeIcon.UserFriends, centre, Theme.Alpha(FriendColour, alpha), px)
                );
            if (rest.StartsWith("\uF8F1"u8))
                return Sync(state, SyncInside.PlayerSync);
            if (rest.StartsWith("\uF8F2"u8))
                return World(state);
            if (rest.StartsWith("\uF8F3"u8))
                return Sync(state, SyncInside.Lightless);
            if (rest.StartsWith("\uF8F4"u8))
                return Sync(state, SyncInside.Lightless + SyncInside.PlayerSync);
            if (rest.StartsWith("\uF8F5"u8))
                return Mark(state, (centre, px, alpha) =>
                    UI.Draw.Icon(FontAwesomeIcon.Flag, centre, Theme.Alpha(CompanyColour, alpha), px)
                );
            if (rest.StartsWith("\uF8F6"u8))
                return Inked(state, FontAwesomeIcon.Language);
            if (rest.StartsWith("\uF8F7"u8))
                return Inked(state, FontAwesomeIcon.EyeSlash);
            if (rest.Length > 2)
            {
                var c = (char)(((rest[0] & 0xF) << 12) | ((rest[1] & 0x3F) << 6) | (rest[2] & 0x3F));
                if (c is >= FirstStatus and <= LastStatus)
                    return Status(state, (uint)(c - FirstStatus));
                if (Names.Mask.IsBar(c))
                    return Name(state, c, on);
                if (Columns.IsGap(c))
                    return Columns.Gap(state, c);
                if (c is >= FirstPlugin and <= LastPlugin && c - FirstPlugin < plugins.Count)
                    return FromPlugin(state, plugins[c - FirstPlugin]);
            }
        }

        if (broken)
            return default;
        var n = Emoji.Match(state.Span[at..], out var file);
        return n == 0 ? default : Picture(state, n, file);
    }

    private SeStringReplacementEntity Picture(scoped in SeStringDrawState state, int n, string file)
    {
        var big = state.LineHeight > state.FontSize * 2;
        var size = MathF.Round(big ? state.LineHeight * 0.88f : state.FontSize * 1.12f);
        return new SeStringReplacementEntity(
            n,
            new Vector2(size + 1, state.LineHeight),
            (scoped in SeStringDrawState s, int _, Vector2 offset) =>
            {
                if (Get(file, size) is not { } tex)
                {
                    Misses++;
                    return;
                }
                var y = MathF.Round(big ? (s.LineHeight - size) / 2 : s.LineHeight - size);
                var alpha = (uint)(Math.Clamp(s.Opacity, 0, 1) * 255) << 24;
                s.Draw(tex.Handle, offset + new Vector2(0, y), new Vector2(size), Vector2.Zero, Vector2.One, alpha | 0xFFFFFF);
            }
        );
    }

    private SeStringReplacementEntity FromPlugin(scoped in SeStringDrawState state, PluginIcon from)
    {
        var size = MathF.Round(state.FontSize * 1.05f);
        return new SeStringReplacementEntity(
            3,
            new Vector2(size + 1, state.LineHeight),
            (scoped in SeStringDrawState s, int _, Vector2 offset) =>
            {
                if (s.DrawList.IsNull)
                    return;
                var y = MathF.Round(LetterMiddle(s) - (size / 2));
                if (!DrawPlugin(from, s.ScreenOffset + offset + new Vector2(0, y), size, Math.Clamp(s.Opacity, 0, 1)))
                    Misses++;
            }
        );
    }

    private SeStringReplacementEntity Sync(scoped in SeStringDrawState state, string by) =>
        Mark(
            state,
            (centre, px, alpha) => SyncLook.Draw(by, centre, px, Theme.Alpha(LightlessColour, alpha), Theme.Alpha(SyncColour, alpha)),
            1.5f
        );

    private static SeStringReplacementEntity Mark(scoped in SeStringDrawState state, Action<Vector2, float, float> draw, float wide = 1.25f)
    {
        var px = MathF.Round(state.FontSize * 0.68f);
        var width = MathF.Ceiling(px * wide) + 3;
        return new SeStringReplacementEntity(
            3,
            new Vector2(width, state.LineHeight),
            (scoped in SeStringDrawState s, int _, Vector2 offset) =>
            {
                if (s.DrawList.IsNull)
                    return;
                draw(s.ScreenOffset + offset + new Vector2(width / 2, LetterMiddle(s)), px, Math.Clamp(s.Opacity, 0, 1));
            }
        );
    }

    // One of the game's icons, without the empty room around it.
    public IDalamudTextureWrap? GameIcon(uint icon, float size)
    {
        var px = Math.Clamp((int)size, 8, 72);
        if (cache.TryGetValue(("game" + icon, px), out var t))
            return t;
        if (ImGui.GetFrameCount() is var f && f != frame)
            (frame, made) = (f, 0);
        if (++made > PerFrame)
            return null;
        try
        {
            if (IconArt.Load(icon, px) is { } bytes)
                t = MakeTexture(px, bytes);
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "Could not load the game's icon {Icon}", icon);
        }
        if (t is not null)
            own.Add(t.Handle);
        return cache[("game" + icon, px)] = t;
    }

    // Small, on the corner of the name.
    // Being away is on the corner of the name, and the others are in line with the icons after it.
    private SeStringReplacementEntity Status(scoped in SeStringDrawState state, uint status)
    {
        var corner = status == Game.Statuses.Away;
        var size = MathF.Round(state.FontSize * (corner ? 0.7f : 0.86f));
        var room = corner ? 0 : 3;
        return new SeStringReplacementEntity(
            3,
            new Vector2(size + room, state.LineHeight),
            (scoped in SeStringDrawState s, int _, Vector2 offset) =>
            {
                if (GameIcon(Game.Statuses.Icon(status), size) is not { } tex)
                {
                    Misses++;
                    return;
                }
                var top = MathF.Round(LetterMiddle(s) - (corner ? (s.FontSize * 0.34f) + (size * 0.3f) : size / 2));
                var alpha = (uint)(Math.Clamp(s.Opacity, 0, 1) * 255) << 24;
                s.Draw(tex.Handle, offset + new Vector2(room / 2, top), new Vector2(size), Vector2.Zero, Vector2.One, alpha | 0xFFFFFF);
            }
        );
    }

    // In the colour of the text it is with.
    private static SeStringReplacementEntity Inked(scoped in SeStringDrawState state, FontAwesomeIcon icon)
    {
        var px = MathF.Round(state.FontSize * 0.74f);
        var width = MathF.Ceiling(px * 1.3f) + 2;
        return new SeStringReplacementEntity(
            3,
            new Vector2(width, state.LineHeight),
            (scoped in SeStringDrawState s, int _, Vector2 offset) =>
            {
                if (s.DrawList.IsNull)
                    return;
                var centre = s.ScreenOffset + offset + new Vector2(width / 2, LetterMiddle(s));
                UI.Draw.Icon(icon, centre, Theme.Alpha(s.Color | 0xFF000000, Math.Clamp(s.Opacity, 0, 1)), px);
            }
        );
    }

    private SeStringReplacementEntity Name(scoped in SeStringDrawState state, char who, bool on) =>
        new(3, new Vector2(UI.Draw.BarWidth(state.FontSize), state.LineHeight), (scoped in SeStringDrawState s, int _, Vector2 offset) =>
        {
            if (s.DrawList.IsNull)
                return;
            var c = UI.Draw.BarColour(who);
            if (on)
                c = Theme.Mix(c, OnColour, 0.45f);
            bars.Add((s.ScreenOffset + offset + new Vector2(0, LetterMiddle(s)), s.FontSize, Theme.Alpha(c, Math.Clamp(s.Opacity, 0, 1))));
        });

    public void DrawBars()
    {
        if (bars.Count == 0)
            return;
        var dl = UI.Draw.List;
        foreach (var (at, font, colour) in bars)
            UI.Draw.Bar(dl, at, font, colour);
        bars.Clear();
    }

    private SeStringReplacementEntity World(scoped in SeStringDrawState state)
    {
        var big = state.FontSize > 19;
        var size = new Vector2(17, 15) * (big ? state.FontSize / 16 : 1);
        return new SeStringReplacementEntity(
            3,
            new Vector2(MathF.Ceiling(size.X) + 2, state.LineHeight),
            (scoped in SeStringDrawState s, int _, Vector2 offset) =>
            {
                if (s.DrawList.IsNull)
                    return;
                if (Sheet() is not { } tex)
                {
                    Misses++;
                    return;
                }
                var c = corner ??= FlowerCorner();
                var from = c + new Vector2(2, 1);
                var to = from + new Vector2(17, 15);
                var all = new Vector2(512, 1024);
                if (big)
                    (from, to) = ((from * 2) + new Vector2(0, 341), (to * 2) + new Vector2(0, 341));
                s.Draw(
                    tex.Handle,
                    offset + new Vector2(1, MathF.Round(LetterMiddle(s) - (size.Y / 2))),
                    size,
                    from / all,
                    to / all,
                    ((uint)(Math.Clamp(s.Opacity, 0, 1) * 255) << 24) | 0xFFFFFF
                );
            }
        );
    }

    private static Vector2 FlowerCorner()
    {
        const int Id = (int)Dalamud.Game.Text.SeStringHandling.BitmapFontIcon.CrossWorld;
        var d = Svc.Data.GetFile("common/font/gfdata.gfd")?.Data ?? [];
        for (var i = 16; i + 16 <= d.Length; i += 16)
            if (BitConverter.ToUInt16(d, i) == Id)
                return new Vector2(BitConverter.ToUInt16(d, i + 2), BitConverter.ToUInt16(d, i + 4));
        return new Vector2(100, 100);
    }

    private static float LetterMiddle(scoped in SeStringDrawState s)
    {
        var ((min, max), ink) = (UI.Draw.Box(s.Font, 'H'), Ink.Of(s.Font, 'H'));
        // The text drawer rounds each of these, so do the same to land on the same pixels.
        var (top, foot) = (MathF.Round(min.Y * s.FontSizeScale), MathF.Round(max.Y * s.FontSizeScale));
        return MathF.Round((s.LineHeight - s.FontSize) / 2) + top + ((foot - top) * (ink.Y + ink.W) / 2);
    }

    public void Dispose()
    {
        foreach (var t in cache.Values)
            t?.Dispose();
        cache.Clear();
        raster?.Dispose();
    }
}
