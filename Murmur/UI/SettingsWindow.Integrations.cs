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
        ("Moodles", "Moodles", "Shows players' Moodles"),
        ("Lifestream", "Lifestream", "Travel to addresses in chat, suggestions for /li"),
        ("PlayerTrack", NameChanges.PlayerTrack, "Follows players' new names and worlds"),
        ("Bypass Emote", OtherPlugins.BypassEmote, "Emotes you don't own in the list, and to return"),
        ("Babel", Translation.Babel, "Translations show in the chat they're from"),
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
            Check("Babel translations in the chat they're from", ref c.Translations, "Otherwise in Alerts.");
        WebPart(c);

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
