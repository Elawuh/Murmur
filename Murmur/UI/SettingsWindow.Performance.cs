using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void Performance(Configuration c)
    {
        var profiling = plugin.Profiling;
        Check("Profiling", ref profiling, "Measures Murmur and keeps a log. No names or messages in it.", () => c.Profiling = profiling);
        if (profiling)
        {
            ShowLog();
            ImGui.TextUnformatted(
                plugin.Cost is { Milliseconds: > 0 and var ms, Whole: var whole }
                    ? $"Murmur takes {ms:0.00} ms of each frame{(whole > 0 ? $" ({ms / whole:0.0%})" : "")}."
                    : "Measuring..."
            );
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("60 fps is 16.7 ms per frame.");
            Breakdown();
        }

        ImGui.TextDisabled("These cost the most. Switched off, they don't run at all.");

        if (People.SyncOn)
        {
            Section("Sync plugins");
            SyncPairs(c);
            if (c.PairTab)
            {
                using var indent = ImRaii.PushIndent();
                PairParts(c);
            }

            var icons = c.SyncIcon || c.ListSync;
            Check("Sync icons", ref icons, "Checks once a second.", () => c.SyncIcon = c.ListSync = icons);
        }

        Section("Players");
        Check("Who's targeting me", ref c.Watchers, "Checks several times a second.");
        Check("Nearby players", ref c.ZoneTab, "Checks once a second.");
        Check("Show Moodles", ref c.Moodles, "Only runs while a side tab is open.");
        Check("Friends' online status", ref c.OnlineDots);
        if (c.NameColours)
        {
            Check("Colour names by job", ref c.JobColours, "Checks once a second.");
            Check("Colour names by hair (experimental)", ref c.HairColours, "Checks once a second.");
        }

        Section("Chat");
        Check("Server info bar", ref c.BarInChat);
        Check("Job icons", ref c.JobIcons, "Checks once a second.");
        Check("Check spelling", ref c.Spelling, "Only runs while you type.", StartSpelling);
    }

    private void ShowLog()
    {
        ImGui.SameLine();
        var there = File.Exists(plugin.CostFile);
        using (ImRaii.Disabled(!there))
            if (Button("Show log"))
                UI.Draw.ShowFile(plugin.CostFile);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            UI.Draw.Tip(there ? "Opens its folder." : "Ready in ten seconds.");
    }

    private void SyncPairs(Configuration c) =>
        Check(
            "Sync pairs",
            ref c.PairTab,
            c.PreferSync.Length > 0 ? "The preferred sync only works while this is on." : "Checks every few seconds."
        );

    private void PairParts(Configuration c)
    {
        Check("Animations and VFX", ref c.PairEffects, "Checks every file Penumbra loads.");
        Check("Lightfinder and nearby syncshells", ref c.Broadcasts, "PlayerSync must be listening.");
    }
}
