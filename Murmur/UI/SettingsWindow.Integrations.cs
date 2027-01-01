using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Game;
using Murmur.Text;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private static readonly (string Name, string Id, string Adds)[] Supported =
    [
        .. People.SyncPlugins.Select(s => (s.Name, s.Plugin, "Sync icons and the pairs list")),
        ("Penumbra", Penumbra.Name, "Marks modded emotes"),
        ("Moodles", "Moodles", "Shows players' Moodles"),
        ("Lifestream", "Lifestream", "Travel from chat, /li suggestions"),
        ("PlayerTrack", NameChanges.PlayerTrack, "Follows name and world changes"),
        ("Bypass Emote", OtherPlugins.BypassEmote, "Emotes you don't own"),
        ("Babel", Translation.Babel, "Translations under messages"),
        ("Cherry Pie", "CherryPie", "Its ring opens above Murmur"),
        ("Chat Alerts", "ChatAlerts", "Keeps its highlighted words"),
    ];

    private void Integrations(Configuration c)
    {
        Section("Works with");
        if (ImGui.BeginTable("plugins", 3))
        {
            foreach (var (name, id, adds) in Supported)
                Row(name, OtherPlugins.State(id), adds, false);
            ImGui.EndTable();
        }

        ImGui.TextDisabled("All optional.");
        if (OtherPlugins.IsOn(Translation.Babel))
            Check("Babel translations under messages", ref c.Translations, "When off, they're in Alerts.");
        if (OtherPlugins.IsOn(Penumbra.Name))
            Check("Mark modded emotes", ref c.ModdedEmotes, "In the emote picker and while typing.");
        if (OtherPlugins.IsOn("Moodles"))
            Check("Show Moodles", ref c.Moodles);
        FollowNames(c);
        Preferred(c);

        Section("Clashes with");
        if (!ImGui.BeginTable("clashes", 3))
            return;
        Row("Chat 2", OtherPlugins.State(OtherPlugins.ChatTwo), "Turn it off to use Murmur", true);
        ImGui.EndTable();
    }

    private void Row(string name, PluginState state, string about, bool clash)
    {
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(name);
        ImGui.TableNextColumn();
        using (
            ImRaii.PushColor(
                ImGuiCol.Text,
                state != PluginState.On ? plugin.Theme.Dim
                    : clash ? plugin.Theme.Accent
                    : plugin.Theme.Good
            )
        )
            ImGui.TextUnformatted(
                state switch
                {
                    PluginState.On => "On",
                    PluginState.Off => "Off",
                    _ => "Not installed",
                }
            );
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(about);
    }
}
