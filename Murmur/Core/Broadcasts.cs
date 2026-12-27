namespace Murmur.Core;

// Someone who turned on Lightfinder, and a syncshell that someone nearby offers to everyone.
public sealed record Finder(string Name, string World);

public sealed record OpenShell(string Plugin, string Name, string By, int Members, bool Joined);

public sealed record Broadcasts(IReadOnlyList<Finder> Finders, IReadOnlyList<OpenShell> Shells)
{
    public static readonly Broadcasts None = new([], []);
}
