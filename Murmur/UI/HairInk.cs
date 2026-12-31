using Murmur.Core;

namespace Murmur.UI;

// Hair can be as dark as the window behind it. It gets as light as it takes to read it, with what it really looks like
// as a glow. On a light theme the other way around.
public static class HairInk
{
    private static readonly Dictionary<(uint, uint, float), uint> known = [];

    // Only those get a glow, or it would blur the ones that are nearly the same.
    private const float Hidden = 2.4f;

    private static float Readable => 1 + (8 * Theme.HairContrast);

    public static bool Glows(Theme t, uint hair) => Theme.Contrast(hair, t.Raise) < Hidden && Of(t, hair) != hair;

    public static uint Of(Theme t, uint hair)
    {
        var goal = Readable;
        if (known.TryGetValue((hair, t.Raise, goal), out var k))
            return k;
        if (known.Count > 1000)
            known.Clear();
        return known[(hair, t.Raise, goal)] = Read(t, hair, goal);
    }

    // Highlights are what it fades into. How it moves, and a glow for everyone, stay as they were chosen.
    public static NameLook Look(Theme t, HairLook hair, NameLook every)
    {
        var look = every.Copy();
        if (hair.Second != 0 && hair.Second != hair.Main)
            (look.Gradient, look.To) = (true, Of(t, hair.Second));
        if (Glows(t, hair.Main))
            (look.Glow, look.GlowColour) = (true, hair.Main);
        return look;
    }

    // Nothing where the hair can be seen as it is.
    public static uint Behind(Theme t, HairLook hair) =>
        hair.Second == 0 ? hair.Main
        : Glows(t, hair.Second) ? hair.Second
        : t.Raise;

    private static uint Read(Theme t, uint hair, float goal)
    {
        var colour = hair;
        for (var i = 1; i <= 40 && Theme.Contrast(colour, t.Raise) < goal; i++)
            colour = t.Light ? Theme.Mix(hair, 0xFF000000, i / 40f) : Lighter(hair, i / 40f);
        return colour;
    }

    // First as strong as the colour goes, and only then paler.
    private static uint Lighter(uint c, float by)
    {
        var most = Math.Max(1, Math.Max(c & 255, Math.Max((c >> 8) & 255, (c >> 16) & 255)));
        var full = Math.Min(255f / most, 12);
        uint Part(int s) => (uint)Math.Min(255, ((c >> s) & 255) * full) << s;
        var strong = Part(0) | Part(8) | Part(16) | 0xFF000000;
        return by < 0.5f ? Theme.Mix(c, strong, by * 2) : Theme.Mix(strong, 0xFFFFFFFF, (by * 2) - 1);
    }
}
