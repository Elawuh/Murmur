using Dalamud.Game.Text.SeStringHandling;
using Lumina.Excel.Sheets;

namespace Murmur.Game;

// The game's list of online states: away, busy, mentor and so on.
public static class Statuses
{
    public const int Disconnected = 5,
        Offline = 10,
        Busy = 12,
        Pvp = 13,
        Away = 17,
        Posing = 18,
        Recruiting = 26,
        OtherWorld = 40,
        InDuty = 43,
        Online = 47;

    // Two with the same icon.
    private const uint OldMentor = 11,
        PveMentor = 28;

    private static readonly Lazy<List<uint>> order = new(() =>
        Svc.Data.GetExcelSheet<OnlineStatus>().Where(s => s.Icon > 0 && s.RowId is > 0 and < 64).OrderBy(Rank).Select(s => s.RowId).ToList()
    );

    // Some have no place in the game's order: its own people and events go first, and duties next to being in one.
    private static int Rank(OnlineStatus s) =>
        s.Priority > 0 ? s.Priority
        : s.RowId < 10 ? 0
        : 11;

    private static readonly Lazy<List<uint>> all = new(() =>
        order.Value.Where(s => Tells(s) && Kind(s) == s).OrderByDescending(s => s is Busy or Away or Posing).ToList()
    );

    // Those that can be picked.
    public static IReadOnlyList<uint> All => all.Value;

    // There is one bit for each. Those picked, with the one that the game would show first.
    public static IEnumerable<uint> In(ulong bits, List<uint> of) =>
        order.Value.Where(s => (bits & Bit(s)) != 0 && Tells(s) && of.Contains(Kind(s)));

    public static ulong Bits(List<uint> of) => order.Value.Where(s => of.Contains(Kind(s))).Aggregate(0ul, (all, s) => all | Bit(s));

    public static ulong Bit(uint status) => status < 64 ? 1ul << (int)status : 0;

    // Mentors, returners and new adventurers, who stay that while they do something else.
    private static readonly uint[] lasting = [OldMentor, 27, PveMentor, 29, 30, 31, 32];
    public static readonly ulong Lasting = lasting.Aggregate(0ul, (all, s) => all | Bit(s));

    // The same ones, as the game puts them in front of names in the Novice Network.
    public static uint Standing(BitmapFontIcon icon) =>
        icon switch
        {
            BitmapFontIcon.Mentor => 27,
            BitmapFontIcon.MentorPvE => 28,
            BitmapFontIcon.MentorCrafting => 29,
            BitmapFontIcon.MentorPvP => 30,
            BitmapFontIcon.Returner => 31,
            BitmapFontIcon.NewAdventurer => 32,
            _ => 0,
        };

    // On a name in chat.
    public static IEnumerable<uint> InChat(ulong near, byte standing, bool novice, Configuration c)
    {
        var all = near | Bit(standing);
        if (!c.NoviceOnly)
            return In(all, c.ChatStatusIcons);
        return novice ? In(all, [.. c.ChatStatusIcons, .. lasting]) : In(all & ~Lasting, c.ChatStatusIcons);
    }

    // A duty only counts for PvP, with the same icon. Parties with people from other worlds have their own, and so do some Game Masters. They look nearly the same.
    private static uint Kind(uint status) =>
        status switch
        {
            1 or 3 => 2,
            OldMentor => PveMentor,
            38 => 36,
            39 => 37,
            InDuty => Pvp,
            _ => status,
        };

    // Whether it is about what someone does, and not an invite, someone who can't be found or just online.
    // The game no longer uses the last two: sword for hire and trial adventurer.
    private static bool Tells(uint status) => status is not (0 or (>= 6 and <= Offline) or Online or 24 or 44);

    public static uint Icon(uint status) => Svc.Data.GetExcelSheet<OnlineStatus>().GetRowOrDefault(status)?.Icon ?? 0;

    public static string Name(uint status) => Svc.Data.GetExcelSheet<OnlineStatus>().GetRowOrDefault(status)?.Name.ExtractText() ?? "";
}
