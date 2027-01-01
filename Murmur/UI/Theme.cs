using System.Buffers.Binary;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

// Colours, as 0xAABBGGRR like ImGui wants them.
public sealed class Theme
{
    public const string OwnName = "Mine";

    public static readonly Theme[] All =
    [
        new()
        {
            Name = "Plum",
            Light = false,
            Bg = Hex("271a2c"),
            Side = Hex("1b111f"),
            Raise = Hex("402d47"),
            Line = Hex("5d4565"),
            Ink = Hex("f8eff9"),
            Dim = Hex("c4aeca"),
            Accent = Hex("ffab96"),
            On = Hex("33150e"),
        },
        new()
        {
            Name = "Smoke",
            Light = false,
            Bg = Hex("121114"),
            Side = Hex("0a090b"),
            Raise = Hex("2c2930"),
            Line = Hex("48434d"),
            Ink = Hex("f3f0f4"),
            Dim = Hex("b3abb8"),
            Accent = Hex("d79bef"),
            On = Hex("2a0f36"),
        },
        new()
        {
            Name = "Paper",
            Light = true,
            Bg = Hex("ffffff"),
            Side = Hex("e9e4eb"),
            Raise = Hex("ece8ed"),
            Line = Hex("cfc7d2"),
            Ink = Hex("221c25"),
            Dim = Hex("655b69"),
            Accent = Hex("7d2a98"),
            On = Hex("ffffff"),
        },
    ];
    private static Configuration? config;
    private static Theme? own;
    private static Dictionary<string, uint> people = [];
    public static NameColours Assigned = new([]);
    public static Func<string, string> Main = n => n;
    public static Func<string, HairLook?> Hair = _ => null;

    public required string Name { get; init; }

    public required bool Light { get; init; }

    public required uint Bg { get; init; }

    public required uint Side { get; init; }

    public required uint Raise { get; init; }

    public required uint Line { get; init; }

    public required uint Ink { get; init; }

    public required uint Dim { get; init; }

    public required uint Accent { get; init; }

    public required uint On { get; init; }

    public IReadOnlyList<uint> NameSet => Light ? NameColours.Light : NameColours.Dark;

    public uint Speech => Picked("rp:speech") ?? (Light ? Hex("7c5608") : Hex("f7e0a8"));

    public uint Action => Picked("rp:action") ?? Colour("", XivChatType.StandardEmote);

    public uint Ooc => Picked("rp:ooc") ?? Dim;

    public uint Good => Plain(Convs.Novice);

    public uint Link => Plain(Convs.Company);

    public uint Away => Light ? Hex("9a6a0c") : Hex("f0b44f");

    public uint Busy => Light ? Hex("c03a3a") : Hex("f27272");

    public uint Posing => Light ? Hex("a03c8c") : Hex("eb9bd8");

    public uint Lightless => Light ? Hex("6b3fb0") : Hex("c8b0ff");

    public static void Use(Configuration c)
    {
        config = c;
        own = c.MyTheme.Bg == 0 ? null : Build(c.MyTheme);
        NameArt.Use(c);
        people = c.PeopleColours.Where(p => c.Uses(p.Key)).GroupBy(p => p.Key.Split('@')[0]).ToDictionary(g => g.Key, g => g.First().Value);
    }

    private static Theme Build(OwnTheme o)
    {
        var light = Bright(o.Bg) > 0.5f;
        return new Theme
        {
            Name = OwnName,
            Light = light,
            Bg = o.Bg,
            Side = o.Side,
            Raise = o.Raise,
            Ink = o.Ink,
            Dim = o.Dim,
            Accent = o.Accent,
            Line = Mix(o.Raise, o.Ink, 0.18f),
            On = InkOn(o.Accent),
        };
    }

    // Tinted by channel but as bright as any other bubble, so text and names stay as readable as in Say.
    public uint Bubble(string conv) => conv == Convs.Near ? Raise : Mix(Raise, AsBrightAs(Colour(conv), Raise), 0.85f);

    private static uint AsBrightAs(uint colour, uint other)
    {
        var goal = Luminance(other);
        var darken = Luminance(colour) > goal;
        float low = 0,
            high = 1;
        for (var i = 0; i < 10; i++)
        {
            var mid = (low + high) / 2;
            if (Luminance(Mix(colour, darken ? 0xFF000000 : 0xFFFFFFFF, mid)) > goal == darken)
                low = mid;
            else
                high = mid;
        }

        return Mix(colour, darken ? 0xFF000000 : 0xFFFFFFFF, high);
    }

    public static float Contrast(uint a, uint b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05f) / (Math.Min(x, y) + 0.05f);
    }

    private static float Luminance(uint c)
    {
        static float Linear(uint v) => v / 255f is var s && s <= 0.04045f ? s / 12.92f : MathF.Pow((s + 0.055f) / 1.055f, 2.4f);
        return (0.2126f * Linear(c & 255)) + (0.7152f * Linear((c >> 8) & 255)) + (0.0722f * Linear((c >> 16) & 255));
    }

    public static uint InkOn(uint back) => Bright(back) > 0.45f ? Mix(back, 0xFF000000, 0.82f) : 0xFFFFFFFF;

    // The window's own light or dark, whichever is easier to see there.
    public uint Over(uint back) => Contrast(Bg, back) >= Contrast(Ink, back) ? Bg : Ink;

    public static float Bright(uint c) => (((c & 255) * 0.299f) + (((c >> 8) & 255) * 0.587f) + (((c >> 16) & 255) * 0.114f)) / 255;

    public OwnTheme Copy() =>
        new()
        {
            Bg = Bg,
            Side = Side,
            Raise = Raise,
            Ink = Ink,
            Dim = Dim,
            Accent = Accent,
        };

    private static uint? Picked(string key) => config is not null && config.Colours.TryGetValue(key, out var c) ? c : null;

    public static string Key(string conv) =>
        Convs.IsTell(conv) ? "tell"
        : Convs.IsLinkshell(conv) ? conv[..2]
        : conv;

    public static Theme Get(string name)
    {
        if (name == OwnName && own is not null)
            return own;
        foreach (var t in All)
            if (t.Name == name)
                return t;
        return All[0];
    }

    public static bool HasPicked(string name) => people.ContainsKey(Main(name));

    // Plain is the text it stands in, which it fades into.
    public NameArt.Paint NamePaint(string name, uint? without = null, uint? plain = null, byte job = 0) =>
        NameArt.Of(this, name, config?.NameColours == false && without is { } w ? w : FullColour(name, job), NameStrength, plain ?? Ink);

    public static float HairContrast => (config?.HairContrast ?? 45) / 100f;
    private static float NameStrength => (config?.NameStrength ?? 100) / 100f;
    public static float AlertStrength => (config?.AlertStrength ?? 100) / 100f;

    public uint NameColour(string name, uint? plain = null, byte job = 0) => Mix(plain ?? Ink, FullColour(name, job), NameStrength);

    public uint PluginColour(string name, uint? plain = null) => Mix(plain ?? Ink, FullColour(name), AlertStrength);

    // One of the game's text colours, which has a set for dark windows and one for light.
    public static uint GameColour(uint id, bool light)
    {
        if (Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.UIColor>().GetRowOrDefault(id) is not { } row)
            return 0xFFFFFFFF;
        return BinaryPrimitives.ReverseEndianness(light ? row.Light : row.Dark);
    }

    // As it was picked, for where it can be changed.
    public uint FullColour(string name, byte job = 0)
    {
        name = Main(name);
        if (people.TryGetValue(name, out var picked))
            return picked;
        if (HairOf(name) is { } hair)
            return HairInk.Of(this, hair.Main);
        return config is { JobColours: true } && JobNames.Role(job) is not JobRole.None and var role
            ? RoleColour(role)
            : NameSet[Assigned.Of(name)];
    }

    // Unless they have a colour of their own.
    public static HairLook? HairOf(string name) =>
        config is { HairColours: true, NameColours: true } && !HasPicked(name) ? Hair(Main(name)) ?? Hair(name) : null;

    public static string Key(JobRole role) => "job:" + role.ToString().ToLowerInvariant();

    // Like the game's job icons.
    public uint RoleColour(JobRole role) =>
        Picked(Key(role))
        ?? role switch
        {
            JobRole.Tank => Light ? Hex("2f4fc4") : Hex("8ba6ff"),
            JobRole.Healer => Light ? Hex("1f6e2e") : Hex("7fdc8c"),
            JobRole.Damage => Light ? Hex("b02a2a") : Hex("ff8f8a"),
            JobRole.Crafter => Light ? Hex("7a3fa6") : Hex("cfa6f2"),
            JobRole.Gatherer => Light ? Hex("735600") : Hex("ecd071"),
            _ => Ink,
        };

    // A linkshell's own colour goes before the one for all of them.
    public uint Colour(string conv) => (Convs.IsLinkshell(conv) ? Picked(conv) : null) ?? Picked(Key(conv)) ?? Plain(conv);

    private uint Plain(string conv) =>
        conv switch
        {
            Convs.Company => Light ? Hex("0b6479") : Hex("8fdcf0"),
            Convs.Party or Convs.Pvp => Light ? Hex("2a55b0") : Hex("a8c4ff"),
            Convs.Novice => Light ? Hex("4c6410") : Hex("b7e07a"),
            Convs.Alerts or Convs.Log or Convs.Battle => Light ? Hex("6a5611") : Hex("e2d5a4"),
            _ when Convs.IsTell(conv) => Light ? Hex("a52a70") : Hex("ffb3da"),
            _ when Convs.IsLinkshell(conv) => Light ? Hex("4c6410") : Hex("cbe886"),
            _ => Ink,
        };

    // Say, Yell and Shout share a tab, so its colour alone can't tell them apart.
    public uint Colour(Target to) =>
        to.Chan switch
        {
            Chan.Yell => Colour(to.Conv, XivChatType.Yell),
            Chan.Shout => Colour(to.Conv, XivChatType.Shout),
            Chan.Alliance => Colour(to.Conv, XivChatType.Alliance),
            _ => Colour(to.Conv),
        };

    public uint Mine(string conv, XivChatType type) =>
        conv == Convs.Near && type is not (XivChatType.Yell or XivChatType.Shout) ? Accent : Colour(conv, type);

    public uint Colour(string conv, XivChatType type) =>
        (
            type switch
            {
                XivChatType.Yell => Picked("yell"),
                XivChatType.Shout => Picked("shout"),
                XivChatType.Alliance => Picked("alliance"),
                XivChatType.StandardEmote or XivChatType.CustomEmote => Picked("emote"),
                _ => null,
            }
        )
        ?? type switch
        {
            XivChatType.Yell => Light ? Hex("7c5608") : Hex("f5e07a"),
            XivChatType.Shout => Light ? Hex("9a3f12") : Hex("ffb27a"),
            XivChatType.Alliance => Light ? Hex("9a3f12") : Hex("ffc08a"),
            XivChatType.StandardEmote or XivChatType.CustomEmote => Light ? Hex("0f6650") : Hex("9fe6cf"),
            XivChatType.Damage => Light ? Hex("9b2c2c") : Hex("ffb0a0"),
            XivChatType.Healing => Light ? Hex("4c6410") : Hex("b7e07a"),
            XivChatType.GainBuff or XivChatType.LoseBuff => Light ? Hex("0b6479") : Hex("8fdcf0"),
            XivChatType.GainDebuff or XivChatType.LoseDebuff => Light ? Hex("a52a70") : Hex("ffb3da"),
            XivChatType.Miss or XivChatType.Action or XivChatType.Item => Ink,
            XivChatType.ErrorMessage or XivChatType.SystemError => Light ? Hex("9b2c2c") : Hex("ff9d9d"),
            _ => Colour(conv),
        };

    public IDisposable Push(float scale)
    {
        var c = ImRaii
            .PushColor(ImGuiCol.Text, Ink)
            .Push(ImGuiCol.TextDisabled, Dim)
            .Push(ImGuiCol.WindowBg, Bg)
            .Push(ImGuiCol.PopupBg, Bg)
            .Push(ImGuiCol.ChildBg, 0u)
            .Push(ImGuiCol.Border, Line)
            .Push(ImGuiCol.FrameBg, Raise)
            .Push(ImGuiCol.FrameBgHovered, Mix(Raise, Ink, 0.08f))
            .Push(ImGuiCol.FrameBgActive, Mix(Raise, Ink, 0.12f))
            .Push(ImGuiCol.Button, Raise)
            .Push(ImGuiCol.ButtonHovered, Mix(Raise, Ink, 0.12f))
            .Push(ImGuiCol.ButtonActive, Mix(Raise, Ink, 0.2f))
            .Push(ImGuiCol.Header, Raise)
            .Push(ImGuiCol.HeaderHovered, Mix(Raise, Ink, 0.08f))
            .Push(ImGuiCol.HeaderActive, Mix(Raise, Ink, 0.15f))
            .Push(ImGuiCol.Tab, Raise)
            .Push(ImGuiCol.TabHovered, Mix(Raise, Ink, 0.2f))
            .Push(ImGuiCol.TabActive, Mix(Raise, Accent, 0.35f))
            .Push(ImGuiCol.TabUnfocused, Raise)
            .Push(ImGuiCol.TabUnfocusedActive, Mix(Raise, Accent, 0.35f))
            .Push(ImGuiCol.TitleBg, Side)
            .Push(ImGuiCol.TitleBgActive, Side)
            .Push(ImGuiCol.CheckMark, Accent)
            .Push(ImGuiCol.SliderGrab, Accent)
            .Push(ImGuiCol.SliderGrabActive, Accent)
            .Push(ImGuiCol.TextSelectedBg, Alpha(Accent, 0.4f))
            .Push(ImGuiCol.ScrollbarBg, 0u)
            .Push(ImGuiCol.ScrollbarGrab, Alpha(Dim, 0.35f))
            .Push(ImGuiCol.ScrollbarGrabHovered, Alpha(Dim, 0.6f))
            .Push(ImGuiCol.ScrollbarGrabActive, Dim)
            .Push(ImGuiCol.ResizeGrip, 0u)
            .Push(ImGuiCol.ResizeGripHovered, Alpha(Dim, 0.4f))
            .Push(ImGuiCol.ResizeGripActive, Dim)
            .Push(ImGuiCol.Separator, Line);
        var s = ImRaii
            .PushStyle(ImGuiStyleVar.WindowRounding, 12 * scale)
            .Push(ImGuiStyleVar.PopupRounding, 10 * scale)
            .Push(ImGuiStyleVar.FrameRounding, 6 * scale)
            // ImGui draws and grabs a bar 6 px thinner than this, so anything less is hard to get hold of.
            .Push(ImGuiStyleVar.ScrollbarSize, 8 + (6 * scale))
            .Push(ImGuiStyleVar.GrabMinSize, 20 * scale)
            .Push(ImGuiStyleVar.ScrollbarRounding, 4 * scale)
            .Push(ImGuiStyleVar.WindowBorderSize, 0f)
            .Push(ImGuiStyleVar.PopupBorderSize, 1f)
            .Push(ImGuiStyleVar.FrameBorderSize, 0f);
        return new Both(c, s);
    }

    public static uint Hex(string s)
    {
        var v = Convert.ToUInt32(s, 16);
        return 0xFF000000 | ((v & 0xFF) << 16) | (v & 0xFF00) | (v >> 16);
    }

    private const int Breath = 2400;

    public static float Pulse() => 0.5f - (0.5f * MathF.Cos((float)(Environment.TickCount64 % Breath) / Breath * MathF.Tau));

    // Behind a name that flashes. Any further from the accent and the name gets hard to read.
    public uint Lit(float pulse) => Mix(Accent, Bg, 0.2f * (1 - pulse));

    // Behind the square of a tell, which has a colour of its own. An icon would be lost on anything in between.
    public uint Blink(bool icon) => icon ? Lit(Pulse()) : Alpha(Accent, 0.2f + (0.5f * Pulse()));

    // The most a window is coloured in, with what is in it still easy to read.
    public const float Tint = 0.18f;

    public void Flash(TellFlash how, ImDrawListPtr dl, Vector2 from, Vector2 to, float fade, float round, ImDrawFlags corners)
    {
        if (how != TellFlash.Outline)
            dl.AddRectFilled(from, to, Alpha(Accent, Tint * Pulse() * fade), round, corners);
        if (how == TellFlash.Full)
            return;
        // Strongest at the edge and gone a little way in.
        var deep = (int)UI.Draw.Px(14);
        for (var i = 0; i < deep; i++)
        {
            var left = 1 - (i / (float)deep);
            var inset = new Vector2(i + 0.5f);
            dl.AddRect(
                from + inset,
                to - inset,
                Alpha(Accent, left * left * (0.2f + (0.5f * Pulse())) * fade),
                Math.Max(1, round - inset.X),
                corners,
                1
            );
        }
    }

    // A filled shape without a hard edge.
    public static void Soft(ImDrawListPtr dl, Vector2 from, Vector2 to, uint colour, float round)
    {
        const int Steps = 4;
        for (var i = 1; i <= Steps; i++)
        {
            // Starts a little outside, so that it looks as big as one that doesn't flash.
            var inset = new Vector2((i - 2) * Math.Max(1, UI.Draw.Px(0.8f)));
            // Each lies on the ones before it, so that together they go up evenly.
            dl.AddRectFilled(from + inset, to - inset, Alpha(colour, 1f / (Steps + 1 - i)), Math.Max(1, round - inset.X));
        }
    }

    public static uint Alpha(uint c, float a) => (c & 0xFFFFFF) | ((uint)(Math.Clamp(a, 0, 1) * (c >> 24)) << 24);

    public static uint Mix(uint a, uint b, float t)
    {
        uint M(int s) => (uint)MathF.Round((((a >> s) & 0xFF) * (1 - t)) + (((b >> s) & 0xFF) * t)) << s;
        return M(0) | M(8) | M(16) | M(24);
    }

    private sealed class Both(IDisposable a, IDisposable b) : IDisposable
    {
        public void Dispose()
        {
            b.Dispose();
            a.Dispose();
        }
    }
}
