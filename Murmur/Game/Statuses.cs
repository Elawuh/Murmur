using Lumina.Excel.Sheets;

namespace Murmur.Game;

// The game's list of online states: away, busy, mentor and so on.
public static class Statuses
{
    public const int Offline = 10,
        Busy = 12,
        Away = 17,
        Posing = 18,
        OtherWorld = 40,
        Online = 47;

    private static readonly Lazy<List<uint>> order = new(() =>
        Svc
            .Data.GetExcelSheet<OnlineStatus>()
            .Where(s => s.List && s.Priority > 0 && s.RowId < 64)
            .OrderBy(s => s.Priority)
            .Select(s => s.RowId)
            .ToList()
    );

    // In a list of people there is one bit for each. Of several this is the one that the game shows.
    public static uint First(ulong bits) => order.Value.Find(s => (bits & (1ul << (int)s)) != 0);

    // Whether it says something that isn't clear already. Those before it are about invites and who can't be found.
    public static bool Tells(uint status) => status is > Offline and not (OtherWorld or Online);

    public static uint Icon(uint status) => Svc.Data.GetExcelSheet<OnlineStatus>().GetRowOrDefault(status)?.Icon ?? 0;

    public static string Name(uint status) => Svc.Data.GetExcelSheet<OnlineStatus>().GetRowOrDefault(status)?.Name.ExtractText() ?? "";
}
