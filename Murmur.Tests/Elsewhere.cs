using System.Reflection;

// Where it is winter in England, UTC and the time on the clock are the same, and mixing them up goes unnoticed.
internal static class Elsewhere
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    // This program thinks it is in India from here on.
    public static bool Go()
    {
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
            var cache = typeof(TimeZoneInfo).GetField("s_cachedData", Any)!.GetValue(null)!;
            _ = DateTime.Now;
            cache.GetType().GetField("_localTimeZone", Any)!.SetValue(cache, zone);
            var year = cache.GetType().GetField("_oneYearLocalFromUtc", Any);
            if (year is not null)
            {
                var made = year.FieldType.GetConstructors(Any)[0];
                var now = DateTime.UtcNow.Year;
                year.SetValue(
                    cache,
                    made.Invoke([
                        .. made.GetParameters()
                            .Select(p =>
                                p.ParameterType == typeof(int) ? now
                                : p.ParameterType == typeof(TimeSpan) ? (object)zone.BaseUtcOffset
                                : null
                            ),
                    ])
                );
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"The clock could not be moved: {e.Message}");
        }

        return Math.Abs((DateTime.Now - DateTime.UtcNow).TotalHours - 5.5) < 0.1;
    }
}
