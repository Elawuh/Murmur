namespace Murmur.Core;

// The player's own order for the tabs of the main window. All tells move as one, and stay sorted by who wrote last.
public static class TabOrder
{
    public const string Tells = "tells";

    public static string Key(string conv) => Convs.IsTell(conv) ? Tells : conv;

    // What isn't in the player's order yet comes after the one it usually follows.
    public static List<string> Of(IEnumerable<string> own, IEnumerable<string> usual)
    {
        var all = own.Distinct().ToList();
        var at = 0;
        foreach (var key in usual.Distinct())
        {
            var now = all.IndexOf(key);
            if (now < 0)
                all.Insert(now = at, key);
            at = now + 1;
        }

        return all;
    }

    // To the place it has among the ones that can be seen now.
    public static List<string> Move(List<string> all, string key, IReadOnlyList<string> others, int to)
    {
        var next = all.Where(k => k != key).ToList();
        next.Insert(to == 0 ? next.IndexOf(others[0]) : next.IndexOf(others[to - 1]) + 1, key);
        return next;
    }
}
