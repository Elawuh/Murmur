using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;

namespace Murmur.UI;

// Glow and gradients on names. The letters are drawn first, by whatever draws them, in a colour nothing else uses.
// Then those letters are found again and coloured by where they are. So movement needs no new text.
public static unsafe class NameArt
{
    // Eight copies lie over each other, so each has to be faint or together they swallow the letters.
    private const float OnDark = 0.17f,
        OnLight = 0.1f;

    // Hair as it is, behind letters that had to be lighter.
    private const float Behind = 0.33f;

    private static NameLook every = new();
    private static Dictionary<string, NameLook> looks = [];
    private static readonly Dictionary<(uint, bool), uint> partners = [];
    private static readonly Vector2[] Around =
    [
        new(-1, -1),
        new(0, -1),
        new(1, -1),
        new(-1, 0),
        new(1, 0),
        new(-1, 1),
        new(0, 1),
        new(1, 1),
    ];

    public static void Use(Configuration c)
    {
        every = c.EveryName;
        looks = c.PeopleLooks.Where(p => c.Uses(p.Key)).GroupBy(p => p.Key.Split('@')[0]).ToDictionary(g => g.Key, g => g.First().Value);
    }

    public static NameLook LookOf(string name) => looks.GetValueOrDefault(Theme.Main(name)) ?? every;

    public static Paint Of(Theme t, string name, uint colour, float strength, uint plain)
    {
        var p = Of(t, name, colour);
        if (strength >= 1)
            return p;
        if (strength <= 0)
            return new Paint(plain, 0, 0, 0, false);
        uint Less(uint c) => c == 0 ? 0 : Theme.Mix(plain, c, strength);
        return p with
        {
            Colour = Less(p.Colour),
            To = Less(p.To),
            Glow = Less(p.Glow),
            GlowTo = Less(p.GlowTo),
            Strength = p.Strength * strength,
        };
    }

    private static Paint Of(Theme t, string name, uint colour)
    {
        var look = looks.GetValueOrDefault(Theme.Main(name));
        uint behind = 0;
        if (look is null && Theme.HairOf(name) is { } hair && !Names.Mask.On)
        {
            look = HairInk.Look(t, hair, every);
            if (HairInk.Glows(t, hair.Main))
                behind = HairInk.Behind(t, hair);
        }

        look ??= every;
        if (Names.Mask.On || !(look.Glow || look.Gradient))
            return new Paint(colour, 0, 0, 0, false);
        var to =
            !look.Gradient ? 0
            : look.To != 0 ? look.To
            : Partner(t, colour);
        if (!look.Glow)
            return new Paint(colour, to, 0, 0, look.Moves);
        var strength =
            behind != 0 ? Behind
            : t.Light ? OnLight
            : OnDark;
        if (look.GlowColour != 0)
            return new Paint(colour, to, look.GlowColour, behind != 0 ? behind : look.GlowColour, look.Moves, strength);
        uint Pale(uint c) =>
            c == 0 ? 0
            : t.Light ? c
            : Theme.Mix(c, 0xFFFFFFFF, 0.3f);
        return new Paint(Pale(colour), Pale(to), colour, to == 0 ? colour : to, look.Moves, strength);
    }

    public static uint Partner(Theme t, uint colour)
    {
        if (partners.TryGetValue((colour, t.Light), out var p))
            return p;
        if (partners.Count > 500)
            partners.Clear();
        static uint Rgb(uint c) => ((c & 255) << 16) | (c & 0xFF00) | ((c >> 16) & 255);
        return partners[(colour, t.Light)] = t.NameSet.MinBy(c => NameColours.Clash(Rgb(colour), Rgb(c)));
    }

    public static void Shade(ImDrawListPtr dl, int from, in Paint p, float alpha)
    {
        ref var all = ref dl.VtxBuffer;
        var v = all.Data;
        var (ink, edge) = (p.Ink & 0xFFFFFF, p.Edge & 0xFFFFFF);
        var (min, max) = (float.MaxValue, float.MinValue);
        for (var i = from; i < all.Size; i++)
        {
            if ((v[i].Col & 0xFFFFFF) != ink)
                continue;
            min = Math.Min(min, v[i].Pos.X);
            max = Math.Max(max, v[i].Pos.X);
        }

        if (max <= min)
            return;
        var time = p.Moves ? (float)(ImGui.GetTime() % 60) : 0;
        var strength = alpha * p.Strength * Breath(p, time);
        for (var i = from; i < all.Size; i++)
        {
            var c = v[i].Col & 0xFFFFFF;
            var letter = c == ink;
            if (!letter && (p.Glow == 0 || c != edge))
                continue;
            var at = Along(p, (v[i].Pos.X - min) / (max - min), time);
            if (letter)
                v[i].Col = (p.To == 0 ? p.Colour & 0xFFFFFF : Theme.Mix(p.Colour, p.To, at) & 0xFFFFFF) | (v[i].Col & 0xFF000000);
            else
                v[i].Col = (Theme.Mix(p.Glow, p.GlowTo, at) & 0xFFFFFF) | ((uint)(Math.Clamp(strength, 0, 1) * 255) << 24);
        }
    }

    // How far between the two colours.
    private static float Along(in Paint p, float at, float time)
    {
        at = Math.Clamp(at, 0, 1);
        return p.Moves ? 0.5f - (0.5f * MathF.Cos(MathF.Tau * ((at / 2) - (time / 5)))) : at;
    }

    private static float Breath(in Paint p, float time) => p.Moves ? 0.7f + (0.3f * MathF.Sin(time * MathF.Tau / 3)) : 1;

    // The square with someone's letter, which looks like their name does.
    public static void Square(ImDrawListPtr dl, Vector2 from, Vector2 to, in Paint p, float round, float alpha)
    {
        var time = p.Moves ? (float)(ImGui.GetTime() % 60) : 0;
        var first = dl.VtxBuffer.Size;
        if (p.Glow != 0)
        {
            var strength = 1.7f * p.Strength * Breath(p, time) * alpha;
            for (var i = 3; i > 0; i--)
            {
                var more = new Vector2(i * Math.Max(1, UI.Draw.Px(1)));
                dl.AddRectFilled(from - more, to + more, Theme.Alpha(p.Glow | 0xFF000000, strength), round + more.X);
            }

            Blend(dl, first, from.X, to.X, p, p.Glow, p.GlowTo, time);
            first = dl.VtxBuffer.Size;
        }

        dl.AddRectFilled(from, to, Theme.Alpha(p.Colour | 0xFF000000, alpha), round);
        if (p.To != 0)
            Blend(dl, first, from.X, to.X, p, p.Colour, p.To, time);
    }

    private static void Blend(ImDrawListPtr dl, int first, float left, float right, in Paint p, uint a, uint b, float time)
    {
        ref var all = ref dl.VtxBuffer;
        var v = all.Data;
        for (var i = first; i < all.Size; i++)
            v[i].Col = (Theme.Mix(a, b, Along(p, (v[i].Pos.X - left) / (right - left), time)) & 0xFFFFFF) | (v[i].Col & 0xFF000000);
    }

    public static void Text(Vector2 at, in Paint p, string text, float alpha = 1)
    {
        if (p.Plain)
        {
            Draw.Text(at, Theme.Alpha(p.Colour, alpha), text);
            return;
        }
        var dl = Draw.List;
        var from = dl.VtxBuffer.Size;
        at = Draw.Round(at);
        if (p.Glow != 0)
            foreach (var o in Around)
                dl.AddText(at + o, p.Edge, text);
        dl.AddText(at, Theme.Alpha(p.Ink, alpha), text);
        Shade(dl, from, p, alpha);
    }

    public readonly record struct Paint(uint Colour, uint To, uint Glow, uint GlowTo, bool Moves, float Strength = 0)
    {
        public bool Plain => To == 0 && Glow == 0;
        public uint Ink => (Colour ^ 0x010000) | 0xFF000000;
        public uint Edge => (Glow ^ 0x000001) | 0xFF000000;
    }
}
