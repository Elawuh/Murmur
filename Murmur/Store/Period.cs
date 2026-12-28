using System.Globalization;
using System.Text.RegularExpressions;

namespace Murmur.Store;

public enum TimeUnit
{
    Hours,
    Days,
    Weeks,
}

// Which part of the saved chat to look at: from one moment up to another. Without them it is all of it.
public readonly partial record struct Period(DateTime? From, DateTime? Until)
{
    // Counted back from now instead.
    public int Last { get; init; }
    public TimeUnit Unit { get; init; }

    public bool IsAll => this == default;

    public DateTime? OneDay => From is { TimeOfDay.Ticks: 0 } day && Until == day.AddDays(1) ? day : null;

    public static Period Day(DateTime day) => Days(day, day);

    public static Period Days(DateTime a, DateTime b) => a <= b ? new Period(a.Date, b.Date.AddDays(1)) : Days(b, a);

    public Period At(DateTime now) =>
        Last <= 0
            ? this
            : new Period(
                Unit switch
                {
                    TimeUnit.Hours => now.AddHours(-Last),
                    TimeUnit.Days => now.AddDays(-Last),
                    _ => now.AddDays(-7.0 * Last),
                },
                null
            );

    public bool HasDay(DateTime day) => !(day < From?.Date) && !(day >= Until);

    // Whole days are as they were saved, whatever the clock says now.
    public bool HasTime(DateTime time) =>
        (From is not { TimeOfDay.Ticks: > 0 } from || time >= from) && (Until is not { TimeOfDay.Ticks: > 0 } until || time < until);

    public string Name(DateTime now, bool clock24)
    {
        if (Last > 0)
        {
            var unit = Unit.ToString().ToLowerInvariant();
            return Last == 1 ? $"Last {unit[..^1]}" : $"Last {Last:N0} {unit}";
        }

        if (OneDay is { } day)
            return LongDay(day, now);
        var (from, until) = (Text(From, false, now, clock24), Text(Until, true, now, clock24));
        return from.Length == 0 && until.Length == 0 ? "All time"
            : until.Length == 0 ? "Since " + from
            : from.Length == 0 ? "Until " + until
            : $"{from} to {until}";
    }

    public static string LongDay(DateTime day, DateTime now)
    {
        var date = day.ToString(day.Year == now.Year ? "d MMMM" : "d MMMM yyyy", CultureInfo.InvariantCulture);
        return day == now.Date ? "Today, " + date
            : day == now.Date.AddDays(-1) ? "Yesterday, " + date
            : day.ToString("dddd ", CultureInfo.InvariantCulture) + date;
    }

    // As it stands in the boxes. The last day counts as a whole, so its end is written as that day.
    public static string Text(DateTime? moment, bool until, DateTime now, bool clock24)
    {
        if (moment is not { } t)
            return "";
        var whole = t.TimeOfDay == TimeSpan.Zero;
        if (whole && until)
            t = t.AddDays(-1);
        var date = t.Year == now.Year ? "d MMM" : "d MMM yyyy";
        return t.ToString(
            whole ? date
                : clock24 ? date + " HH:mm"
                : date + " h:mm tt",
            CultureInfo.InvariantCulture
        );
    }

    public static bool Read(string text, bool until, DateTime now, out DateTime? moment)
    {
        moment = null;
        text = text.Trim();
        if (text.Length == 0 || text.Equals("now", StringComparison.OrdinalIgnoreCase))
        {
            if (text.Length > 0 && !until)
                moment = now;
            return true;
        }

        text = Today().Replace(text, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        text = Yesterday().Replace(text, now.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var time = TimeSpan.Zero;
        var clock = Clock().Match(text);
        if (clock.Success)
        {
            if (!TryRead(clock.Value, CultureInfo.InvariantCulture, out var t))
                return false;
            time = t.TimeOfDay;
            text = text[..clock.Index].TrimEnd(' ', ',');
        }

        if (text.Length == 0)
        {
            moment = now.Date + time > now ? now.Date.AddDays(-1) + time : now.Date + time;
            return true;
        }

        if (!ReadDay(text, until ? now.AddDays(31) : now, out var day) || day.Year < 2010 || day.Year > now.Year + 1)
            return false;
        moment = until && !clock.Success ? day.AddDays(1) : day + time;
        return true;
    }

    // Without a year it is the last time that day came round.
    private static bool ReadDay(string text, DateTime latest, out DateTime day)
    {
        day = default;
        if (text.All(char.IsDigit))
            return false;
        // Names of months are in English here. 5/12 is up to the computer, and 28/12 can only be one thing.
        var words = text.Any(char.IsLetter);
        var (first, second) = words
            ? (CultureInfo.InvariantCulture, CultureInfo.CurrentCulture)
            : (CultureInfo.CurrentCulture, CultureInfo.GetCultureInfo("en-GB"));
        if (!Year().IsMatch(text))
        {
            var mark = words ? ' ' : text.FirstOrDefault(c => !char.IsDigit(c), ' ');
            // Four, because of 29 February.
            for (var year = latest.Year; year > latest.Year - 5; year--)
            {
                var whole = $"{text.TrimEnd(mark)}{mark}{year}";
                // In Japan the year goes first.
                var turned = $"{year}{mark}{text}";
                if (
                    (TryRead(whole, first, out day) || TryRead(whole, second, out day) || (!words && TryRead(turned, first, out day)))
                    && day <= latest
                )
                    return true;
            }
        }

        return TryRead(text, first, out day) || TryRead(text, second, out day);
    }

    private static bool TryRead(string text, CultureInfo culture, out DateTime t) =>
        DateTime.TryParse(text, Counted(culture), DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault, out t);

    // Thailand and others write their years in a calendar of their own, but here they are the usual ones.
    private static CultureInfo Counted(CultureInfo culture)
    {
        if (culture.Calendar is GregorianCalendar)
            return culture;
        if (culture.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault() is not { } usual)
            return CultureInfo.InvariantCulture;
        var same = (CultureInfo)culture.Clone();
        same.DateTimeFormat.Calendar = usual;
        return same;
    }

    [GeneratedRegex(@"\btoday\b", RegexOptions.IgnoreCase)]
    private static partial Regex Today();

    [GeneratedRegex(@"\byesterday\b", RegexOptions.IgnoreCase)]
    private static partial Regex Yesterday();

    [GeneratedRegex(@"\d{4}")]
    private static partial Regex Year();

    [GeneratedRegex(@"(?<!\S)(\d{1,2}(:\d\d){1,2}\s*([ap]m)?|\d{1,2}\s*[ap]m)$", RegexOptions.IgnoreCase)]
    private static partial Regex Clock();
}
