using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void Performance(Configuration c)
    {
        ImGui.TextUnformatted($"Murmur takes {plugin.Cost.Milliseconds:0.00} ms of each frame.");
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("At 60 fps a frame is 16.7 ms. This window isn't counted.");
        ImGui.TextDisabled("Anything switched off here stops running.");

        if (People.SyncOn)
        {
            Section("Sync plugins");
            Check("Sync pairs", ref c.PairTab, "The side tab. Goes through all your pairs every few seconds.");
            if (c.PairTab)
            {
                using var indent = ImRaii.PushIndent();
                PairParts(c);
            }
        }

        Section("Players");
        Check("Who's targeting me", ref c.Watchers, "Looks at everyone around you several times a second.");
        Check("Nearby players", ref c.ZoneTab, "Lists everyone around you once a second.");
        Check("Show Moodles", ref c.Moodles, "Only runs while a side tab is open.");
        Check("Online status on friends' tells", ref c.OnlineDots);

        Section("Chat");
        Check("Server info bar", ref c.BarInChat, "The one below the text box.");
        Check("Job icons", ref c.JobIcons, "Looks up everyone's job once a second.");
        Check("Check spelling", ref c.Spelling, "Only runs while you type.", StartSpelling);
    }

    private void PairParts(Configuration c)
    {
        Check("Animations and VFX", ref c.PairEffects, "Which pairs are using modded ones. Listens to every file Penumbra loads.");
        Check("Lightfinder and nearby syncshells", ref c.Broadcasts, "PlayerSync only finds syncshells while it listens for them.");
    }
}
