using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;

namespace Murmur.UI;

// The game's own signs, which everyone sees in chat.
public static partial class Symbols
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

    private static List<(string Title, List<(string Sign, string Name)> All)>? shown;

    private static SeIconChar[] Range(SeIconChar from, int count) => [.. Enumerable.Range((int)from, count).Select(i => (SeIconChar)i)];

    // Leaves out what the game would take out of a message.
    private static List<(string Title, List<(string Sign, string Name)> All)> Usable(Plugin plugin) =>
        Groups
            .Select(g =>
                (
                    g.Title,
                    g.All.Select(c => (Sign: ((char)c).ToString(), Name: Words(c.ToString())))
                        .Where(s => plugin.Outbox.Clean(s.Sign).Length > 0)
                        .ToList()
                )
            )
            .ToList();

    private static string Words(string name) =>
        name == "Hyadelyn" ? "Hydaelyn" : Capitals().Replace(name, m => " " + (m.Length > 1 ? m.Value : m.Value.ToLowerInvariant()));

    public static void Draw(Plugin plugin, string query, Action<string> insert)
    {
        shown ??= Usable(plugin);
        var q = query.Trim();
        var cell = UI.Draw.Px(28);
        var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / cell));
        var any = false;
        foreach (var (title, all) in shown)
        {
            var found = q.Length == 0 ? all : all.FindAll(s => s.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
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
                if (ImGui.IsItemHovered())
                {
                    ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(cell), plugin.Theme.Raise, UI.Draw.Px(6));
                    UI.Draw.Tip(found[i].Name);
                }

                UI.Draw.Text(UI.Draw.Round(at + ((new Vector2(cell) - UI.Draw.Size(found[i].Sign)) / 2)), plugin.Theme.Ink, found[i].Sign);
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
