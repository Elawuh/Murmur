using System.Text.RegularExpressions;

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

public sealed partial record SyncPair(string Plugin, string Uid, PairKind Kind, IReadOnlyList<string> Shells)
{
    public static readonly PairParts[] Parts = [PairParts.Animations, PairParts.Vfx, PairParts.Sounds];

    public IReadOnlyList<string> ShellIds { get; init; } = [];
    public string Alias { get; init; } = "";
    public string Note { get; init; } = "";
    public nint Address { get; init; }
    public bool Paused { get; init; }
    public bool HasProfile { get; init; }
    public ModCost? Cost { get; init; }
    public Heard? Sound { get; init; }
    public PairParts Off { get; init; }
    public IReadOnlyList<string> Animations { get; init; } = [];

    // What they are added by.
    public string Id => Alias.Length > 0 ? Alias : Uid;

    // For someone whose name isn't known.
    public string Label => Note.Length > 0 ? Note : Id;

    public string KindText =>
        Kind switch
        {
            PairKind.Direct => "Direct pair",
            PairKind.Zone => "ZoneSync",
            _ => Shells.Count > 1 ? $"{Shells.Count} syncshells" : "Syncshell",
        };

    // Some fill empty notes with the character's name, which is there already.
    public string NoteOn(string name) => Note == name ? "" : Note;

    public string OffText => Off == PairParts.None ? "" : string.Join(", ", Parts.Where(p => Off.HasFlag(p)).Select(NameOf)) + " off";

    // A syncshell without a name only has a long code, which says little next to real names.
    public string ShellText
    {
        get
        {
            var named = Shells.Where(s => !Code().IsMatch(s)).ToList();
            if (named.Count == 0)
                named = [.. Shells];
            var rest = Shells.Count - named.Count;
            return (Kind == PairKind.Direct && Shells.Count > 0 ? "Also in " : "")
                + string.Join(", ", named)
                + (rest > 0 ? $" and {rest} without a name" : "");
        }
    }

    [GeneratedRegex("^(MSS|LLS)-[A-Z0-9]{6,}$")]
    private static partial Regex Code();

    public static string NameOf(PairParts part) => part == PairParts.Vfx ? "VFX" : part.ToString().ToLowerInvariant();

    public static PairKind KindOf(bool direct, IReadOnlyCollection<bool> zoneShells) =>
        direct ? PairKind.Direct
        : zoneShells.Count > 0 && zoneShells.All(z => z) ? PairKind.Zone
        : PairKind.Shell;
}
