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
            UI.Draw.Tip("60 fps is 16.7 ms per frame.");
        ImGui.TextDisabled("Anything switched off here stops running.");

        if (People.SyncOn)
        {
            Section("Sync plugins");
            Check("Sync pairs", ref c.PairTab, "Checks every few seconds.");
            if (c.PairTab)
            {
                using var indent = ImRaii.PushIndent();
                PairParts(c);
            }
        }

        Section("Players");
        Check("Who's targeting me", ref c.Watchers, "Checks several times a second.");
        Check("Nearby players", ref c.ZoneTab, "Checks once a second.");
        Check("Show Moodles", ref c.Moodles, "Only runs while a side tab is open.");
        Check("Online status on friends' tells", ref c.OnlineDots);

        Section("Chat");
        Check("Server info bar", ref c.BarInChat);
        Check("Job icons", ref c.JobIcons, "Checks once a second.");
        Check("Check spelling", ref c.Spelling, "Only runs while you type.", StartSpelling);
    }

    private void PairParts(Configuration c)
    {
        Check("Animations and VFX", ref c.PairEffects, "Checks every file Penumbra loads.");
        Check("Lightfinder and nearby syncshells", ref c.Broadcasts, "PlayerSync must be listening for syncshells.");
    }
}
