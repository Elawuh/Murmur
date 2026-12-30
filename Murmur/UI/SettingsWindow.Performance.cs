using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private static readonly (Part Part, string Name)[] Drawing =
    [
        (Part.Messages, "Messages"),
        (Part.TextBox, "Text box"),
        (Part.Tabs, "Tabs"),
        (Part.ChatWindow, "Rest of the chat window"),
        (Part.Popouts, "Popouts"),
        (Part.SideTabs, "Side tabs"),
        (Part.Pills, "Pills"),
        (Part.ServerBar, "Server info bar"),
        (Part.OtherWindows, "Other windows"),
        (Part.Layout, "Window layout"),
    ];

    private static readonly (Part Part, string Name)[] Behind =
    [
        (Part.NewMessages, "New messages"),
        (Part.Pairs, "Sync pairs"),
        (Part.Watchers, "Who's targeting me"),
        (Part.Moodles, "Moodles"),
        (Part.People, "Friends, jobs and party"),
        (Part.Checks, "Checks once a second"),
        (Part.Keys, "Keys"),
        (Part.GameChat, "The game's chat"),
        (Part.Browser, "Browser"),
        (Part.Saving, "Saving"),
        (Part.Rest, "Everything else"),
    ];

    private bool breakdown;

    private void Performance(Configuration c)
    {
        plugin.Cost.Ask();
        ImGui.TextUnformatted(
            plugin.Cost.Milliseconds > 0 ? $"Murmur takes {plugin.Cost.Milliseconds:0.00} ms of each frame." : "Measuring..."
        );
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("60 fps is 16.7 ms per frame.");
        var profiling = plugin.Profiling;
        Check("Profiling", ref profiling, "Keeps a log. No names or messages in it.", () => c.Profiling = profiling);
        if (profiling)
            ShowLog();
        if (profiling || plugin.ForDevs)
            Breakdown();

        ImGui.TextDisabled("Anything switched off here stops running.");

        if (People.SyncOn)
        {
            Section("Sync plugins");
            SyncPairs(c);
            if (c.PairTab)
            {
                using var indent = ImRaii.PushIndent();
                PairParts(c);
            }

            Check("Sync icons", ref c.SyncIcon, "Checks once a second.");
        }

        Section("Players");
        Check("Who's targeting me", ref c.Watchers, "Checks several times a second.");
        Check("Nearby players", ref c.ZoneTab, "Checks once a second.");
        Check("Show Moodles", ref c.Moodles, "Only runs while a side tab is open.");
        Check("Friends' online status", ref c.OnlineDots);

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

    private void Breakdown()
    {
        // Kept here, as a page that starts to scroll would forget it.
        ImGui.SetNextItemOpen(breakdown);
        using var node = ImRaii.TreeNode("Breakdown");
        breakdown = node.Success;
        if (!breakdown)
            return;
        Graph();
        using var table = ImRaii.Table("cost", 4, ImGuiTableFlags.SizingFixedFit);
        if (!table)
            return;
        ImGui.TableSetupColumn("name", ImGuiTableColumnFlags.WidthFixed, UI.Draw.Px(190));
        ImGui.TableSetupColumn("average", ImGuiTableColumnFlags.WidthFixed, UI.Draw.Px(65));
        ImGui.TableSetupColumn("highest", ImGuiTableColumnFlags.WidthFixed, UI.Draw.Px(65));
        ImGui.TableSetupColumn("bar", ImGuiTableColumnFlags.WidthFixed, UI.Draw.Px(120));
        var most = Math.Max(0.01, Drawing.Concat(Behind).Max(p => plugin.Cost.Average(p.Part)));
        Costs("Drawing", Drawing, most, true);
        Costs("Behind the scenes", Behind, most, false);
    }

    private void Costs(string title, (Part Part, string Name)[] parts, double most, bool heads)
    {
        ImGui.TableNextColumn();
        ImGui.TextDisabled(title);
        ImGui.TableNextColumn();
        if (heads)
            ImGui.TextDisabled("Average");
        ImGui.TableNextColumn();
        if (heads)
        {
            ImGui.TextDisabled("Highest");
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("In the last 10 seconds");
        }

        ImGui.TableNextColumn();
        foreach (var (part, name) in parts)
        {
            var (average, highest) = (plugin.Cost.Average(part), plugin.Cost.Highest(part));
            using var dim = ImRaii.PushColor(ImGuiCol.Text, plugin.Theme.Dim, highest < 0.0005);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{average:0.000}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{highest:0.000}");
            ImGui.TableNextColumn();
            var at = ImGui.GetCursorScreenPos() + new Vector2(0, UI.Draw.Px(4));
            var size = new Vector2((float)(average / most) * UI.Draw.Px(120), ImGui.GetTextLineHeight() - UI.Draw.Px(8));
            if (size.X >= 1)
                ImGui.GetWindowDrawList().AddRectFilled(at, at + size, plugin.Theme.Accent, UI.Draw.Px(2));
        }
    }

    private void Graph()
    {
        var (t, dl, cost) = (plugin.Theme, ImGui.GetWindowDrawList(), plugin.Cost);
        var (at, size) = (ImGui.GetCursorScreenPos(), new Vector2(UI.Draw.Px(460), UI.Draw.Px(80)));
        ImGui.Dummy(size);
        var top = 0.5;
        for (var i = 0; i < FrameCost.Moments; i++)
            top = Math.Max(top, cost.At(i).Milliseconds * 1.1);
        dl.AddRectFilled(at, at + size, t.Raise, UI.Draw.Px(4));
        var wide = size.X / FrameCost.Moments;
        var pointed = ImGui.IsItemHovered() ? Math.Clamp((int)((ImGui.GetMousePos().X - at.X) / wide), 0, FrameCost.Moments - 1) : -1;
        for (var i = 0; i < FrameCost.Moments; i++)
            dl.AddRectFilled(
                at + new Vector2(wide * i, size.Y * (float)(1 - (cost.At(i).Milliseconds / top))),
                at + new Vector2(wide * (i + 1), size.Y),
                i == pointed ? t.Ink : t.Accent
            );
        UI.Draw.Text(at + new Vector2(UI.Draw.Px(6), UI.Draw.Px(3)), t.Dim, $"{top:0.0} ms");
        if (pointed >= 0 && cost.At(pointed) is { Milliseconds: > 0 } m)
            UI.Draw.Tip($"{m.Milliseconds:0.00} ms\nMostly {Drawing.Concat(Behind).First(p => p.Part == m.Most).Name}");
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
