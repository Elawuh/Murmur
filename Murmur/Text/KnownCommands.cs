using static Murmur.Text.CommandHelp;

namespace Murmur.Text;

// Plugins that explain their commands somewhere else than in the command's help text.
// {design} and the like are filled in from the plugin itself.
public static class KnownCommands
{
    private static readonly (string[] Commands, (string Line, string Detail)[] Lines)[] All =
    [
        (
            ["/glamour"],
            [
                ("apply {design} | <me>", "On you"),
                ("apply {design} | <t>", "On your target"),
                ("revert <me>", "Back to your own look"),
                ("revert <t>", "Your target, back to their own look"),
                ("reapply <me>", "Set your current look again"),
                ("reapplyautomation <me>", "Run your automation again"),
                ("reverttoautomation <me>", "Back to what automation gives you"),
                ("resetdesign <me>", "Automation again, with a new random design"),
                ("copy <me>", "Copy your look"),
                ("automation enable ", "Turn on a set of automated designs"),
                ("automation disable ", "Turn off a set of automated designs"),
                ("applyitem ", "Wear one item"),
            ]
        ),
        (
            ["/penumbra"],
            [
                ("redraw <me>", "Redraw yourself"),
                ("redraw <t>", "Redraw your target"),
                ("collection individual | {collection} | <me>", "For you"),
                ("collection individual | {collection} | <t>", "For your target"),
                ("collection base | {collection}", "For everyone without their own"),
                ("collection ui | {collection}", "For the game's windows"),
                ("mod enable {collection} | {mod}", "Turn a mod on"),
                ("mod disable {collection} | {mod}", "Turn a mod off"),
                ("mod toggle {collection} | {mod}", "Turn a mod on or off"),
                ("enable", "Turn all mods on"),
                ("disable", "Turn all mods off"),
                ("toggle", "Turn all mods on or off"),
                ("reload", "Look for new mods"),
                ("window", "Open or close the window"),
            ]
        ),
        (
            ["/customize"],
            [
                ("profile enable <me>,{profile}", "Turn a profile on"),
                ("profile disable <me>,{profile}", "Turn a profile off"),
                ("profile toggle <me>,{profile}", "Turn a profile on or off"),
            ]
        ),
        (
            ["/honorific"],
            [
                ("title enable ", "Turn a title on"),
                ("title disable ", "Turn a title off"),
                ("title toggle ", "Turn a title on or off"),
                ("random", "Pick a title at random"),
                ("force set ", "Wear a title you type"),
                ("force clear", "Stop wearing it"),
                ("identity set ", "Use another character's titles"),
                ("identity reset", "Use your own titles"),
            ]
        ),
        (
            ["/heels"],
            [
                ("temp set ", "Set a temporary offset"),
                ("temp add ", "Add to your temporary offset"),
                ("temp reset", "Remove your temporary offset"),
                ("temp help", "List what an offset can have"),
                ("emotesync", "Restart emotes together"),
                ("identity set ", "Use another character's settings"),
                ("identity reset", "Use your own settings"),
            ]
        ),
        (
            ["/moodle"],
            [
                .. from act in new[] { "apply", "remove", "toggle" }
                from who in new[] { "self", "target" }
                from what in new[] { "moodle", "preset", "automation" }
                select ($"{act} {who} {what} \"", "Then its name and another \""),
            ]
        ),
    ];

    public static IReadOnlyList<Usage> Of(string command, Func<string, IReadOnlyList<string>> names) =>
        All.Where(k => k.Commands.Contains(command, StringComparer.OrdinalIgnoreCase))
            .SelectMany(k => k.Lines)
            .Select(l => Build(l.Line, l.Detail, names))
            .ToList();

    private static Usage Build(string line, string detail, Func<string, IReadOnlyList<string>> names)
    {
        var steps = new List<Func<IReadOnlyList<Word>>>();
        var fills = new HashSet<int>();
        foreach (var piece in line.Replace("{", "\0{").Replace("}", "}\0").Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (piece[0] == '{')
            {
                var kind = piece[1..^1];
                fills.Add(steps.Count);
                steps.Add(() => names(kind).Select(n => new Word(n, n, char.ToUpperInvariant(kind[0]) + kind[1..])).ToList());
                continue;
            }

            var word = new Word(piece, piece.Trim(' ', '|', ',', '"') is { Length: > 0 } shown ? shown : piece.Trim(), detail);
            steps.Add(() => [word]);
        }

        return new Usage(steps, fills);
    }
}
