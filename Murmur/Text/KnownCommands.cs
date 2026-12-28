using static Murmur.Text.CommandHelp;

namespace Murmur.Text;

// Plugins that explain their commands somewhere else than in the command's help text.
// {design} and the like are filled in from the plugin itself.
public static class KnownCommands
{
    private static readonly (string[] Commands, (string Line, string Detail)[] Lines)[] All =
    [
        (["/murmur"], [("layout {layout}", "Switch to a saved layout")]),
        (
            ["/glamour"],
            [
                ("apply {design} | <me>", "On you"),
                ("apply {design} | <t>", "On your target"),
                ("revert <me>", "Back to your own look"),
                ("revert <t>", "Your target, back to their own look"),
                ("reapply <me>", "Set your current look again"),
                ("reapply <t>", "Set your target's current look again"),
                ("reapplyautomation <me>", "Run your automation again"),
                ("reapplyautomation <t>", "Run your target's automation again"),
                ("reverttoautomation <me>", "Back to what automation gives you"),
                ("reverttoautomation <t>", "The same for your target"),
                ("resetdesign <me>", "Automation again, with a new random design"),
                ("resetdesign <t>", "The same for your target"),
                ("copy <me>", "Copy your look"),
                ("copy <t>", "Copy your target's look"),
                ("save ", "Save a look as a new design"),
                ("update {design} | <me>", "Save your look over a design"),
                ("clearsettings <me>", "Clear Glamourer's temporary mod settings"),
                ("clearsettings all", "Clear them for everyone"),
                ("automation enable ", "Turn on a set of automated designs"),
                ("automation disable ", "Turn off a set of automated designs"),
                ("automation application ", "Choose what an automated design changes"),
                ("applyitem ", "Wear one item"),
                ("applycustomization ", "Change one part of your appearance"),
            ]
        ),
        (
            ["/glamourer"],
            [
                ("qdb", "Show or hide the quick design bar"),
                ("equip", "Show or hide the small equipment bar"),
                ("lock", "Lock or unlock the window"),
                ("automation", "Turn all automation on or off"),
                ("automation on", "Turn all automation on"),
                ("automation off", "Turn all automation off"),
            ]
        ),
        (
            ["/penumbra"],
            [
                ("redraw", "Redraw everyone"),
                ("redraw <me>", "Redraw yourself"),
                ("redraw <t>", "Redraw your target"),
                ("collection individual | {collection} | <me>", "For you"),
                ("collection individual | {collection} | <t>", "For your target"),
                ("collection base | {collection}", "For everyone without their own"),
                ("collection ui | {collection}", "For the game's windows"),
                ("mod enable {collection} | {mod}", "Turn a mod on"),
                ("mod disable {collection} | {mod}", "Turn a mod off"),
                ("mod toggle {collection} | {mod}", "Turn a mod on or off"),
                ("mod inherit {collection} | {mod}", "Use the setting from another collection"),
                ("mod setting {collection} | {mod} | ", "Change one of a mod's options"),
                ("bulktag enable {collection} | ", "Turn on every mod with a tag"),
                ("bulktag disable {collection} | ", "Turn off every mod with a tag"),
                ("bulktag toggle {collection} | ", "Turn them on or off"),
                ("bulktag inherit {collection} | ", "Use the settings from another collection"),
                ("clearsettings", "Clear temporary settings in this collection"),
                ("clearsettings all", "Clear temporary settings in all collections"),
                ("enable", "Turn all mods on"),
                ("disable", "Turn all mods off"),
                ("toggle", "Turn all mods on or off"),
                ("reload", "Look for new mods"),
                ("window", "Open or close the window"),
                ("size", "Put the window back to its normal size"),
            ]
        ),
        (
            ["/customize"],
            [
                ("profile enable <me>,{profile}", "Turn a profile on"),
                ("profile disable <me>", "Turn off the one you have on"),
                ("profile disable <me>,{profile}", "Turn a profile off"),
                ("profile toggle <me>,{profile}", "Turn a profile on or off"),
                ("profile enable <t>,{profile}", "For your target"),
                ("profile disable <t>", "Turn off the one your target has on"),
                ("profile disable <t>,{profile}", "For your target"),
                ("profile toggle <t>,{profile}", "For your target"),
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
                ("temp", "Open or close the temporary offset window"),
                ("temp set ", "Set a temporary offset"),
                ("temp add ", "Add to your temporary offset"),
                ("temp reset", "Remove your temporary offset"),
                ("temp help", "List what an offset can have"),
                ("livepose", "Open or close live posing"),
                ("livepose speed ", "Set your animation speed in percent"),
                ("livepose speed togglefreeze", "Freeze or unfreeze your animation"),
                ("livepose load body ", "Load a pose file for your body"),
                ("livepose load expression ", "Load a pose file for your face"),
                ("livepose reset all", "Undo the whole pose"),
                ("livepose reset body", "Undo the body"),
                ("livepose reset face", "Undo the face"),
                ("livepose reset minion", "Undo your minion's pose"),
                ("emotesync", "Restart emotes together"),
                ("emotesync delay ", "After a number of seconds"),
                ("emotesync random", "Start each at a random point"),
                ("identity set ", "Use another character's settings"),
                ("identity reset", "Use your own settings"),
                ("enable", "Turn Simple Heels on"),
                ("disable", "Turn Simple Heels off"),
                ("toggle", "Turn Simple Heels on or off"),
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
