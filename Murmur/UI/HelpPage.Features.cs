using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Murmur.UI;

// What Murmur can do. A click goes to where it is set, or opens it.
public sealed partial class HelpPage
{
    // Page is a section of the settings, and Label an option or a heading in it. Without a page or a command there is nothing to open.
    public sealed record Feature(string Name, string Does, string Page = "", string Label = "", string Run = "");

    public static readonly (string Group, Feature[] All)[] Features =
    [
        (
            "Chats",
            [
                new("Your own tabs", "Any mix of channels", "Tabs", "Custom tabs"),
                new("Folders", "Right-click a tab to put it in one"),
                new("Popouts", "Drag a tab out, and dock it where you like", "Popouts", "Popouts"),
                new("Popout layouts", "Save them, and switch between them", "Popouts", "Popout layouts"),
                new("Pins", "Right-click a message, then Keep"),
                new("Notes", "Write one and pin it", Run: "note"),
                new("Chat logs", "Search everything that was saved", Run: "logs"),
            ]
        ),
        (
            "Tells and alerts",
            [
                new("Tell windows", "Tabs, one popout, or one for each", "Tells", "Open tells in"),
                new("Reminders", "Right-click a tell, then Remind me"),
                new("Unanswered tells", "Marked until you answer", "Missed messages", "Mark unanswered tells"),
                new("While you were away", "What you missed while AFK", "Missed messages", "Show what you missed while AFK"),
                new("Previews", "New messages pop up for a moment", "Previews", "Previews"),
                new("Flashing", "For tells and channels you choose", "Flashing", "Flashing"),
                new("Highlighted words", "Your name, or anything else", "Highlighted words", "Highlighted words"),
            ]
        ),
        (
            "Writing",
            [
                new("Suggestions", "Commands, emotes, names and places", "Suggestions", "Suggestions"),
                new("Emoji and phrases", "Behind the smiley in the text box"),
                new("Long messages", "Sent in parts", "Text box", "Long messages"),
                new("Spelling", "Checked while you type", "Spelling", "Spelling"),
                new("Enter", "Choose which chat it opens", "Opening and sending", "Open with Enter and chat keys"),
                new("Roleplay colours", "For speech, thoughts and actions", "Colours", "Roleplay"),
            ]
        ),
        (
            "Actions",
            [
                new("Actions and macros", "Your own commands and buttons, in folders", Run: "actions"),
                new("Buttons along the top", "Choose which ones you see", "Window", "Buttons along the top"),
                new("Death roll", "With your target", Run: "roll"),
            ]
        ),
        (
            "Players",
            [
                new("Name colours", "For each player, by job or by hair", "Colours", "Players"),
                new("Nicknames", "Your own names for people", "Nicknames", "Nicknames"),
                new("Favourites", "Their messages stand out", "Favourites", "Favourites"),
                new("Linked characters", "One person, several characters", "Names", "Main's name on alts"),
                new("Side tabs", "Who's nearby, online or targeting you", "Side tabs", "Side tabs"),
                new("Status icons", "Busy, AFK, mentor and more", "Status and targeting", "Icons in lists"),
                new("Hidden names", "For screenshots and streams", "Names", "Hide player names"),
            ]
        ),
        (
            "Window",
            [
                new("Themes", "Ready-made or your own, to share as text", "Theme", "Theme"),
                new("Hiding", "In fights, cutscenes and group pose", "Hiding and duties", "Hiding and duties"),
                new("Duty chat", "A smaller window in duties", "Hiding and duties", "Smaller chat in duties"),
                new("Click-through", "Clicks go to the game behind it", "Window", "Click through all windows"),
                new("Locked windows", "Hold Ctrl to move or dock one", "Window", "Hold Ctrl to unlock"),
                new("Server info bar", "Below the text box", "Window", "Server info bar"),
                new("Other plugins", "What Murmur works with", "Integrations", "Integrations"),
                new("Browser chat", "Read and write on your phone", "Browser", "Chat in a browser"),
            ]
        ),
    ];

    private void DrawFeatures()
    {
        var (wide, first) = (ImGui.GetContentRegionAvail().X, UI.Draw.Px(160));
        foreach (var (group, all) in Features)
        {
            Title(group);
            foreach (var f in all)
            {
                if (f.Page.Length == 0 && f.Run.Length == 0)
                    ImGui.TextUnformatted(f.Name);
                else if (ImGui.Selectable(f.Name, false, ImGuiSelectableFlags.None, new Vector2(wide, 0)))
                    Go(f);
                ImGui.SameLine(first);
                ImGui.TextDisabled(f.Does);
            }
        }
    }

    private void Go(Feature f)
    {
        if (f.Run.Length > 0)
            plugin.Run(f.Run);
        else
            plugin.Settings.OpenAt(f.Page, f.Label);
    }
}
