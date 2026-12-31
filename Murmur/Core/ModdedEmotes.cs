namespace Murmur.Core;

// Which emotes the player's own mods change, and the mod that wins.
public sealed class ModdedEmotes(Func<ModdedEmotes.Mods?> read)
{
    // How Penumbra calls them in its lists.
    public const string Mark = "Emote: ";

    // Changed is what really changes, with the options that are on. Each mod's own list is of everything it could.
    public sealed record Mods(IEnumerable<string> Changed, IReadOnlyList<Mod> On);

    public sealed record Mod(string Name, int Priority, Func<string, bool> Has);

    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(5);

    private Dictionary<string, string> found = [];
    private DateTime next;

    public Func<DateTime> Now = () => DateTime.UtcNow;

    // Empty when it isn't known which, null when nothing changes it.
    public string? Of(string emote) => found.GetValueOrDefault(emote);

    // How many there are, when it was time to ask again.
    public int? Look(bool on)
    {
        if (!on)
        {
            (found, next) = ([], default);
            return null;
        }

        if (Now() < next)
            return null;
        next = Now() + Fresh;
        found = read() is { } mods ? Sort(mods) : [];
        return found.Count;
    }

    private static Dictionary<string, string> Sort(Mods mods)
    {
        var all = new Dictionary<string, string>();
        foreach (var item in mods.Changed)
            if (item.StartsWith(Mark, StringComparison.Ordinal))
                all[item[Mark.Length..]] = mods.On.Where(m => m.Has(item)).MaxBy(m => m.Priority)?.Name ?? "";
        return all;
    }
}
