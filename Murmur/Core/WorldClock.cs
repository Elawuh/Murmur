using System.Globalization;

namespace Murmur.Core;

public enum ClockKind
{
    Local,
    Server,
    Eorzea,
}

public static class WorldClock
{
    // 175 of our seconds are an hour there.
    public static DateTime Eorzea(DateTime utc) => DateTime.UnixEpoch.AddSeconds((utc - DateTime.UnixEpoch).TotalSeconds * 3600 / 175);

    public static string Read(ClockKind kind, DateTime utc, bool full)
    {
        var at = kind switch
        {
            ClockKind.Local => utc.ToLocalTime(),
            ClockKind.Server => utc,
            _ => Eorzea(utc),
        };
        return at.ToString(full ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture);
    }

    public static ClockKind Next(ClockKind kind) => (ClockKind)(((int)kind + 1) % 3);
}
