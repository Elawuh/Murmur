namespace Murmur.Core;

public sealed class NameLook
{
    public bool Glow,
        Gradient,
        Moves;
    public uint GlowColour,
        To;

    public NameLook Copy() =>
        new()
        {
            Glow = Glow,
            Gradient = Gradient,
            Moves = Moves,
            GlowColour = GlowColour,
            To = To,
        };
}
