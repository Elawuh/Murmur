using System.Text.RegularExpressions;

namespace Murmur.Text;

// The words the game fills in by itself, like <t>.
public static partial class Placeholders
{
    public static readonly (string Sign, string Detail)[] All =
    [
        ("<t>", "Current target"),
        ("<me>", "Your name"),
        ("<tt>", "Target of target"),
        ("<mo>", "Under the mouse"),
        ("<f>", "Focus target"),
        ("<lt>", "Last target"),
        ("<le>", "Last enemy"),
        ("<la>", "Last attacker"),
        ("<r>", "Last to send you a tell"),
        ("<c>", "Companion"),
        ("<b>", "Chocobo"),
        ("<pet>", "Pet"),
        ("<hp>", "Your HP"),
        ("<hpp>", "Your HP in percent"),
        ("<mp>", "Your MP"),
        ("<mpp>", "Your MP in percent"),
        ("<thpp>", "Target's HP in percent"),
        ("<fhpp>", "Focus target's HP in percent"),
        ("<pos>", "Your position"),
        ("<flag>", "Your map flag"),
        ("<item>", "Last linked item"),
        ("<status>", "Last linked status"),
        ("<quest>", "Last linked quest"),
        ("<pfinder>", "Your Party Finder listing"),
        ("<job>", "Your job"),
        ("<tjob>", "Target's job"),
        ("<fjob>", "Focus target's job"),
        .. Enumerable.Range(1, 8).Select(n => ($"<{n}>", n == 1 ? "Party member 1, you" : $"Party member {n}")),
        .. Enumerable.Range(1, 8).Select(n => ($"<attack{n}>", $"Marked to attack, {n}")),
        .. Enumerable.Range(1, 3).Select(n => ($"<bind{n}>", $"Marked to bind, {n}")),
        .. Enumerable.Range(1, 2).Select(n => ($"<stop{n}>", $"Marked to ignore, {n}")),
        ("<square>", "Marked with a square"),
        ("<circle>", "Marked with a circle"),
        ("<cross>", "Marked with a cross"),
        ("<triangle>", "Marked with a triangle"),
        ("<se.1>", "Sound effect 1 to 16"),
    ];

    private static readonly HashSet<string> people =
    [
        .. "t target tt t2t f focus lt lasttarget le lastenemy la lastattacker mo mouse me 0 r reply c b p pet square circle cross triangle attack bind stop".Split(
            ' '
        ),
        .. Enumerable.Range(1, 8).Select(n => n.ToString()),
        .. Enumerable.Range(1, 8).Select(n => $"attack{n}"),
        .. Enumerable.Range(1, 3).Select(n => $"bind{n}"),
        .. Enumerable.Range(1, 2).Select(n => $"stop{n}"),
    ];

    public static bool IsSomeone(string sign) => sign.Length > 2 && people.Contains(sign[1..^1].ToLowerInvariant());

    // The ones for a person or thing in the text, each once.
    public static List<string> In(string text) =>
        text.Contains('<') ? Sign().Matches(text).Select(m => m.Value).Where(IsSomeone).Distinct().ToList() : [];

    // What was linked last can be anything, so it is good to see before sending.
    public static IEnumerable<string> Links(string text) =>
        new[] { "<item>", "<flag>" }.Where(s => text.Contains(s, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex("<[A-Za-z0-9]{1,10}>")]
    private static partial Regex Sign();
}
