namespace Murmur.Core;

// A syncshell you are in. Here counts who of it is around you.
public sealed record SyncShell(string Plugin, string Id, string Name, bool Paused)
{
    public int Here { get; init; }
}
