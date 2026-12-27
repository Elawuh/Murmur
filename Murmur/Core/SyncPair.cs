namespace Murmur.Core;

public enum PairKind
{
    Direct,
    Shell,
    Zone,
}

[Flags]
public enum PairParts
{
    None = 0,
    Animations = 1,
    Vfx = 2,
    Sounds = 4,
}

public sealed record SyncPair(string Plugin, string Uid, PairKind Kind, IReadOnlyList<string> Shells)
{
    public static readonly PairParts[] Parts = [PairParts.Animations, PairParts.Vfx, PairParts.Sounds];

    public nint Address { get; init; }
    public bool Paused { get; init; }
    public bool HasProfile { get; init; }
    public ModCost? Cost { get; init; }
    public Heard? Sound { get; init; }
    public PairParts Off { get; init; }
    public IReadOnlyList<string> Animations { get; init; } = [];

    public string About(bool hideShells)
    {
        var shells = hideShells ? "" : string.Join(", ", Shells);
        var kind = Kind switch
        {
            PairKind.Direct => "direct pair" + (shells.Length > 0 ? ", also in " + shells : ""),
            PairKind.Zone => "ZoneSync",
            _ => shells.Length > 0 ? "syncshell " + shells : "syncshell",
        };
        var off = string.Join(", ", Parts.Where(p => Off.HasFlag(p)).Select(NameOf));
        var state =
            Paused ? " (paused)"
            : off.Length > 0 ? $" ({off} off)"
            : "";
        return $"{Plugin}: {kind}{state}";
    }

    public static string NameOf(PairParts part) => part == PairParts.Vfx ? "VFX" : part.ToString().ToLowerInvariant();

    public static PairKind KindOf(bool direct, IReadOnlyCollection<bool> zoneShells) =>
        direct ? PairKind.Direct
        : zoneShells.Count > 0 && zoneShells.All(z => z) ? PairKind.Zone
        : PairKind.Shell;
}
