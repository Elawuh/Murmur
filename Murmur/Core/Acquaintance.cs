namespace Murmur.Core;

// What Murmur knows about someone besides their name.
public sealed record Acquaintance
{
    public required string Name { get; init; }
    public string Nickname { get; init; } = "";
    public bool Away { get; init; }
    public bool Friend { get; init; }
    public bool Company { get; init; }
    public string Tag { get; init; } = "";
    public bool Finder { get; init; }

    // Away, in group pose and so on.
    public IReadOnlyList<uint> Doing { get; init; } = [];
    public string PairedIn { get; init; } = "";
    public string Before { get; init; } = "";

    // Their other characters.
    public IReadOnlyList<string> Also { get; init; } = [];
    public IReadOnlyList<SyncPair> Syncs { get; init; } = [];

    public bool Known =>
        Away
        || Friend
        || Company
        || Finder
        || Nickname.Length + Tag.Length + PairedIn.Length + Before.Length + Also.Count + Syncs.Count + Doing.Count > 0;
}
