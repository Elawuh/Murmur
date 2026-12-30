using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;

namespace Murmur.UI;

// Signs the game's own font has, so everyone sees them in chat.
public static unsafe partial class Symbols
{
    private static readonly (string Title, SeIconChar[] All)[] Groups =
    [
        ("Letters", Range(SeIconChar.BoxedLetterA, 26)),
        (
            "Numbers",
            [.. Range(SeIconChar.BoxedNumber0, 32), .. Range(SeIconChar.BoxedOutlinedNumber0, 10), .. Range(SeIconChar.Number0, 10)]
        ),
        ("Roman numerals", Range(SeIconChar.BoxedRoman1, 6)),
        (
            "Shapes",
            [
                SeIconChar.Circle,
                SeIconChar.Square,
                SeIconChar.Cross,
                SeIconChar.Triangle,
                SeIconChar.Hexagon,
                SeIconChar.Prohibited,
                SeIconChar.BoxedStar,
                SeIconChar.BoxedPlus,
                SeIconChar.BoxedQuestionMark,
                SeIconChar.ArrowRight,
                SeIconChar.ArrowDown,
            ]
        ),
        (
            "Game",
            [
                SeIconChar.Gil,
                SeIconChar.HighQuality,
                SeIconChar.Collectible,
                SeIconChar.Glamoured,
                SeIconChar.GlamouredDyed,
                SeIconChar.ItemLevel,
                SeIconChar.Dice,
                SeIconChar.Hydaelyn,
                SeIconChar.BotanistSprout,
                SeIconChar.CrossWorld,
                SeIconChar.LinkMarker,
                SeIconChar.Buff,
                SeIconChar.Debuff,
                SeIconChar.Experience,
                SeIconChar.ExperienceFilled,
                SeIconChar.QuestSync,
                SeIconChar.QuestRepeatable,
                SeIconChar.EurekaLevel,
                SeIconChar.Clock,
                SeIconChar.TimeAm,
                SeIconChar.TimePm,
                .. Range(SeIconChar.Instance1, 9),
            ]
        ),
        (
            "Mouse",
            [
                SeIconChar.MouseNoClick,
                SeIconChar.MouseLeftClick,
                SeIconChar.MouseRightClick,
                SeIconChar.MouseBothClick,
                SeIconChar.MouseWheel,
                .. Range(SeIconChar.Mouse1, 5),
            ]
        ),
    ];

    public static readonly (string Title, (string Sign, string Name)[] All)[] Written =
    [
        (
            "Hearts and stars",
            [
                ("♥", "Heart"),
                ("♡", "White heart"),
                ("★", "Star"),
                ("☆", "White star"),
                ("♪", "Music note"),
                ("♭", "Flat"),
                ("♯", "Sharp"),
                ("☀", "Sun"),
                ("☁", "Cloud"),
                ("☂", "Umbrella"),
                ("☃", "Snowman"),
                ("✓", "Tick"),
                ("♀", "Female"),
                ("♂", "Male"),
                ("♠", "Spade"),
                ("♣", "Club"),
                ("♦", "Diamond suit"),
                ("♤", "White spade"),
                ("♧", "White club"),
                ("♢", "White diamond suit"),
                ("※", "Note mark"),
                ("†", "Dagger"),
                ("‡", "Double dagger"),
                ("∞", "Infinity"),
                ("〒", "Postal mark"),
            ]
        ),
        (
            "Lines and arrows",
            [
                ("←", "Arrow left"),
                ("↑", "Arrow up"),
                ("→", "Arrow right"),
                ("↓", "Arrow down"),
                ("⇒", "Double arrow right"),
                ("⇔", "Double arrow both ways"),
                ("●", "Black circle"),
                ("○", "White circle"),
                ("◎", "Bullseye"),
                ("■", "Black square"),
                ("□", "White square"),
                ("◆", "Black diamond"),
                ("◇", "White diamond"),
                ("▲", "Black triangle"),
                ("△", "White triangle"),
                ("▼", "Black triangle down"),
                ("▽", "White triangle down"),
                ("•", "Bullet"),
                ("…", "Dots"),
                ("―", "Long dash"),
                ("「", "Open quote"),
                ("」", "Close quote"),
                ("『", "Open double quote"),
                ("』", "Close double quote"),
                ("【", "Open bracket"),
                ("】", "Close bracket"),
                ("《", "Open double angle"),
                ("》", "Close double angle"),
            ]
        ),
    ];

    private static List<(string Title, List<(string Sign, string Name)> All)>? shown;

    private static SeIconChar[] Range(SeIconChar from, int count) => [.. Enumerable.Range((int)from, count).Select(i => (SeIconChar)i)];

    // Leaves out what the game would take out of a message.
    private static List<(string Title, List<(string Sign, string Name)> All)> Usable(Plugin plugin) =>
        Written
            .Concat(
                Groups.Select(g => (g.Title, All: g.All.Select(c => (Sign: ((char)c).ToString(), Name: Words(c.ToString()))).ToArray()))
            )
            .Select(g => (g.Title, g.All.Where(s => plugin.Outbox.Clean(s.Sign).Length > 0).ToList()))
            .ToList();

    // One the font doesn't have would show as a question mark.
    private static bool Drawn(string sign) => ImGui.GetFont().FindGlyphNoFallback(sign[0]) != null;

    private static string Words(string name) =>
        name == "Hyadelyn" ? "Hydaelyn" : Capitals().Replace(name, m => " " + (m.Length > 1 ? m.Value : m.Value.ToLowerInvariant()));

    public static void Draw(Plugin plugin, string query, Action<string> insert)
    {
        shown ??= Usable(plugin);
        var (q, kept) = (query.Trim(), plugin.Config.SymbolKept);
        var groups = shown;
        if (q.Length == 0 && kept.Count > 0)
            groups =
            [
                (
                    Picker.Kept,
                    kept.Select(k => shown.SelectMany(g => g.All).FirstOrDefault(s => s.Sign == k)).Where(s => s.Sign is not null).ToList()
                ),
                .. shown,
            ];
        var cell = UI.Draw.Px(28);
        var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / cell));
        var any = false;
        foreach (var (title, all) in groups)
        {
            var found = all.FindAll(s => Drawn(s.Sign) && s.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
            if (found.Count == 0)
                continue;
            any = true;
            ImGui.TextDisabled(title);
            var from = ImGui.GetCursorPos();
            for (var i = 0; i < found.Count; i++)
            {
                ImGui.SetCursorPos(from + (new Vector2(i % columns, i / columns) * cell));
                var at = ImGui.GetCursorScreenPos();
                if (ImGui.InvisibleButton(title + i, new Vector2(cell)))
                    insert(found[i].Sign);
                if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                {
                    Picker.Flip(kept, found[i].Sign);
                    plugin.SaveQuietly();
                }

                if (ImGui.IsItemHovered())
                {
                    ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(cell), plugin.Theme.Raise, UI.Draw.Px(6));
                    UI.Draw.Tip($"{found[i].Name}\n{Picker.KeepTip(kept, found[i].Sign)}");
                }

                UI.Draw.Text(UI.Draw.Round(at + ((new Vector2(cell) - UI.Draw.Size(found[i].Sign)) / 2)), plugin.Theme.Ink, found[i].Sign);
                if (kept.Contains(found[i].Sign))
                    Picker.Star(plugin, at + new Vector2(cell - UI.Draw.Px(5), UI.Draw.Px(6)));
            }

            ImGui.SetCursorPos(from + new Vector2(0, ((found.Count + columns - 1) / columns * cell) + UI.Draw.Px(4)));
        }

        if (!any)
            ImGui.TextDisabled("No symbols match");
        ImGui.Dummy(Vector2.Zero);
    }

    [GeneratedRegex("(?<=[a-z])[A-Z0-9]+")]
    private static partial Regex Capitals();
}
