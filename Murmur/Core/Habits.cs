namespace Murmur.Core;

public static class Habits
{
    private const int Most = 150;
    private const double HalfLife = 14;

    private static double Now(Habit h, DateTime now) => h.Score * Math.Pow(0.5, Math.Max(0, (now - h.At).TotalDays) / HalfLife);

    public static void Use(Dictionary<string, Habit> all, string what, DateTime now)
    {
        var h = all.GetValueOrDefault(what) ?? (all[what] = new Habit { At = now });
        (h.Score, h.At) = (Now(h, now) + 1, now);
        if (all.Count > Most)
            all.Remove(all.Where(x => x.Key != what).MinBy(x => Now(x.Value, now)).Key);
    }

    public static IEnumerable<string> Top(Dictionary<string, Habit> all, DateTime now) =>
        all.OrderByDescending(x => Now(x.Value, now)).ThenByDescending(x => x.Value.At).Select(x => x.Key);
}
