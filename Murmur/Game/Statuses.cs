using Lumina.Excel.Sheets;

namespace Murmur.Game;

// The game's list of online states: away, busy, mentor and so on.
public static class Statuses
{
    public const int Offline = 10,
        Busy = 12,
        Away = 17,
        Posing = 18,
        Recruiting = 26,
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

    private static readonly Lazy<List<uint>> all = new(() =>
        order.Value.Where(s => Tells(s) && Kind(s) == s).OrderByDescending(s => s is Busy or Away or Posing).ToList()
    );

    // Those that can be picked.
    public static IReadOnlyList<uint> All => all.Value;

    // There is one bit for each. Of several this is the one that the game would show, of those picked.
    public static uint First(ulong bits, List<uint> of) => order.Value.Find(s => (bits & Bit(s)) != 0 && Tells(s) && of.Contains(Kind(s)));

    public static ulong Bit(uint status) => status < 64 ? 1ul << (int)status : 0;

    // Parties with people from other worlds have their own, which look nearly the same.
    private static uint Kind(uint status) =>
        status switch
        {
            38 => 36,
            39 => 37,
            _ => status,
        };

    // Whether it says something that isn't clear already. Those before it are about invites and who can't be found.
    private static bool Tells(uint status) => status is > Offline and not (OtherWorld or Online);

    public static uint Icon(uint status) => Svc.Data.GetExcelSheet<OnlineStatus>().GetRowOrDefault(status)?.Icon ?? 0;

    public static string Name(uint status) => Svc.Data.GetExcelSheet<OnlineStatus>().GetRowOrDefault(status)?.Name.ExtractText() ?? "";
}
