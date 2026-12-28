using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Game;

namespace Murmur.UI;

// Murmur's commands and what is easy to miss, for the settings and the welcome window.
public sealed class HelpPage(Plugin plugin)
{
    private const string Home = "https://github.com/elawuh/Murmur";

    private static readonly string[] Tips =
    [
        "Right-click a name, a message or a tab for more.",
        "Drag a tab out of the window to pop it out.",
        "Right-click the buttons at the top to move or hide them.",
        "Tab picks the first suggestion, a number any other.",
        "The up arrow brings back what you last sent.",
    ];

    private static readonly List<(string Line, string Does)> Commands = Read().ToList();
    private WhatsNew? news;
    private bool changes;

    // From the same text that Dalamud shows, so there is only one list.
    private static IEnumerable<(string Line, string Does)> Read()
    {
        var lines = Plugin.Help.ReplaceLineEndings("\n").Split('\n');
        yield return (Plugin.Command, lines[0]);
        foreach (var line in lines)
            if (line.Split(" → ") is [var command, var does])
                yield return (command, does);
    }

    public void Draw()
    {
        var (wide, first) = (ImGui.GetContentRegionAvail().X, UI.Draw.Px(140));
        Title("Commands");
        foreach (var (line, does) in Commands)
        {
            if (ImGui.Selectable(line, false, ImGuiSelectableFlags.None, new Vector2(wide, 0)))
                plugin.Run(line[Plugin.Command.Length..].Trim());
            ImGui.SameLine(first);
            ImGui.TextDisabled(does);
        }

        ImGui.TextUnformatted("/murmur layout");
        ImGui.SameLine(first);
        ImGui.TextDisabled("Switch to a saved layout, by its name");

        Title("Good to know");
        foreach (var tip in Tips)
            ImGui.TextUnformatted(tip);

        news ??= WhatsNew.Read();
        Title($"Murmur {news.Version} by elawuh");
        if (ImGui.Button("What's new"))
            changes = !changes;
        ImGui.SameLine();
        if (ImGui.Button("GitHub page"))
            UI.Draw.OpenLink(Home);
        if (!changes)
            return;
        using var wrap = ImRaii.TextWrapPos(ImGui.GetCursorPosX() + wide);
        foreach (var change in news.Changes)
            ImGui.TextUnformatted(change);
    }

    private static void Title(string text)
    {
        ImGui.Dummy(new Vector2(0, UI.Draw.Px(4)));
        ImGui.TextDisabled(text);
        ImGui.Separator();
    }
}
