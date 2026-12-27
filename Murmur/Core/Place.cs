namespace Murmur.Core;

public sealed record Place(string World, string District, int Ward, int Plot, int Apartment, bool Subdivision, float X = 0, float Y = 0)
{
    public bool IsMap => Ward == 0;

    public string Label =>
        IsMap
            ? FormattableString.Invariant($"X {X:0.0}, Y {Y:0.0}")
            : $"{(District.Length > 0 ? District + ", " : "")}Ward {Ward}, {(Apartment > 0 ? $"Apartment {Apartment}{(Subdivision ? " (subdivision)" : "")}" : $"Plot {Plot}")}";
}
