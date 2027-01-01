using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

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
        (Part.People, "Friends, jobs, hair, party"),
        (Part.WhoIsOnline, "Who is online"),
        (Part.Checks, "Checks once a second"),
        (Part.Keys, "Keys"),
        (Part.GameChat, "The game's chat"),
        (Part.Browser, "Browser"),
        (Part.Saving, "Saving"),
        (Part.Rest, "Everything else"),
    ];

    // One colour for what belongs together, as nobody can tell twenty apart. They can be told apart when colour-blind
    // too, in this order. What isn't here is grey.
    private static readonly (string Name, uint Dark, uint Light, Part[] Parts)[] Groups =
    [
        ("Messages", Theme.Hex("338ced"), Theme.Hex("257de0"), [Part.Messages]),
        ("Chat window", Theme.Hex("e76624"), Theme.Hex("f47230"), [Part.TextBox, Part.Tabs, Part.ChatWindow]),
        ("Popouts and pills", Theme.Hex("00a888"), Theme.Hex("00b894"), [Part.Popouts, Part.Pills]),
        ("Side tabs", Theme.Hex("d28e05"), Theme.Hex("f2a600"), [Part.SideTabs]),
        ("New messages", Theme.Hex("e24d8b"), Theme.Hex("ee7fac"), [Part.NewMessages]),
        ("Players", Theme.Hex("0aac23"), Theme.Hex("008a17"), [Part.Pairs, Part.Watchers, Part.Moodles, Part.People, Part.WhoIsOnline]),
        ("Checks and saving", Theme.Hex("9887ef"), Theme.Hex("6a4ce2"), [Part.Checks, Part.Keys, Part.GameChat, Part.Browser, Part.Saving]),
    ];

    private static readonly int[] GroupOf =
    [
        .. Enum.GetValues<Part>().Select(p => Array.FindIndex(Groups, g => g.Parts.Contains(p))).Select(i => i < 0 ? Groups.Length : i),
    ];

    private bool breakdown;

    private uint GroupColour(int group) =>
        group == Groups.Length ? plugin.Theme.Dim
        : plugin.Theme.Light ? Groups[group].Light
        : Groups[group].Dark;

    private static string PartName(Part part) => Drawing.Concat(Behind).First(p => p.Part == part).Name;

    private void Breakdown()
    {
        // Kept here, as a page that starts to scroll would forget it.
        ImGui.SetNextItemOpen(breakdown);
        using var node = ImRaii.TreeNode("Breakdown");
        breakdown = node.Success;
        if (!breakdown)
            return;
        Session();
        Graph();
        Legend();
        using var table = ImRaii.Table("cost", 6, ImGuiTableFlags.SizingFixedFit);
        if (!table)
            return;
        foreach (
            var (name, wide) in new[] { ("name", 190), ("average", 55), ("highest", 55), ("session", 55), ("memory", 60), ("bar", 90) }
        )
            ImGui.TableSetupColumn(name, ImGuiTableColumnFlags.WidthFixed, UI.Draw.Px(wide));
        var most = Math.Max(0.01, Drawing.Concat(Behind).Max(p => plugin.Cost.Average(p.Part)));
        Costs("Drawing", Drawing, most, true);
        Costs("Behind the scenes", Behind, most, false);
    }

    private void Session()
    {
        var cost = plugin.Cost;
        using (var table = ImRaii.Table("session", 2, ImGuiTableFlags.SizingFixedFit))
        {
            if (!table)
                return;
            var (worst, longest) = (cost.Slowest, cost.Longest);
            var time = worst.At.ToString(plugin.Config.Clock24 ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture);
            Line(
                "Slowest this session",
                worst.Milliseconds > 0 ? $"{worst.Milliseconds:0.0} ms at {time}, mostly {PartName(worst.Most)}" : "-"
            );
            Line("Slow frames this session", $"{cost.SlowFrames}", $"Over {FrameCost.SlowFrame:0} ms");
            Line(
                "Game's longest frame",
                longest.Whole > 0 ? $"{longest.Whole:0} ms, {longest.Murmur:0.0} of it Murmur" : "-",
                "In the last 10 seconds"
            );
        }

        if (Button("Reset session"))
            cost.StartOver();

        static void Line(string name, string value, string help = "")
        {
            ImGui.TableNextColumn();
            ImGui.TextDisabled(name);
            if (help.Length > 0 && ImGui.IsItemHovered())
                UI.Draw.Tip(help);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(value);
        }
    }

    private void Costs(string title, (Part Part, string Name)[] parts, double most, bool heads)
    {
        ImGui.TableNextColumn();
        ImGui.TextDisabled(title);
        Head("Average");
        Head("Highest", "In the last 10 seconds");
        Head("Session", "Highest since it was reset");
        Head("Memory", "New memory each frame");
        ImGui.TableNextColumn();
        foreach (var (part, name) in parts)
        {
            var (average, highest) = (plugin.Cost.Average(part), plugin.Cost.Highest(part));
            var colour = GroupColour(GroupOf[(int)part]);
            using var dim = ImRaii.PushColor(ImGuiCol.Text, plugin.Theme.Dim, highest < 0.0005);
            ImGui.TableNextColumn();
            Swatch(colour);
            ImGui.TextUnformatted(name);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{average:0.000}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{highest:0.000}");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(plugin.Cost.Slowest.Milliseconds > 0 ? $"{plugin.Cost.Session(part):0.000}" : "-");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Memory(plugin.Cost.Bytes(part)));
            ImGui.TableNextColumn();
            var at = ImGui.GetCursorScreenPos() + new Vector2(0, UI.Draw.Px(4));
            var size = new Vector2((float)(average / most) * UI.Draw.Px(90), ImGui.GetTextLineHeight() - UI.Draw.Px(8));
            if (size.X >= 1)
                ImGui.GetWindowDrawList().AddRectFilled(at, at + size, colour, UI.Draw.Px(2));
        }

        void Head(string name, string help = "")
        {
            ImGui.TableNextColumn();
            if (!heads)
                return;
            ImGui.TextDisabled(name);
            if (help.Length > 0 && ImGui.IsItemHovered())
                UI.Draw.Tip(help);
        }
    }

    private static string Memory(long bytes) =>
        bytes == 0 ? "-"
        : bytes < 103 ? "<0.1 KB"
        : $"{bytes / 1024d:0.0} KB";

    // A square before the words, and the cursor behind it.
    private static void Swatch(uint colour)
    {
        var side = UI.Draw.Round(new Vector2(UI.Draw.Px(8)));
        var at = UI.Draw.Round(ImGui.GetCursorScreenPos() + new Vector2(0, (ImGui.GetTextLineHeight() - side.Y) / 2));
        ImGui.GetWindowDrawList().AddRectFilled(at, at + side, colour, UI.Draw.Px(2));
        ImGui.Dummy(side with { Y = 1 });
        ImGui.SameLine(0, UI.Draw.Px(5));
    }

    private void Legend()
    {
        var end = ImGui.GetCursorScreenPos().X + UI.Draw.Px(GraphWide);
        for (var i = 0; i <= Groups.Length; i++)
        {
            var name = i == Groups.Length ? "Other" : Groups[i].Name;
            if (i > 0)
            {
                ImGui.SameLine(0, UI.Draw.Px(12));
                if (ImGui.GetCursorScreenPos().X + UI.Draw.Size(name).X + UI.Draw.Px(13) > end)
                    ImGui.NewLine();
            }

            Swatch(GroupColour(i));
            ImGui.TextDisabled(name);
        }
    }

    private const int GraphWide = 460;

    private void Graph()
    {
        var (t, dl, cost) = (plugin.Theme, ImGui.GetWindowDrawList(), plugin.Cost);
        var (at, size) = (UI.Draw.Round(ImGui.GetCursorScreenPos()), new Vector2(UI.Draw.Px(GraphWide), UI.Draw.Px(100)));
        ImGui.Dummy(size);
        var top = 0.5;
        for (var i = 0; i < FrameCost.Moments; i++)
            top = Math.Max(top, cost.At(i).Milliseconds * 1.1);
        dl.AddRectFilled(at, at + size, t.Raise, UI.Draw.Px(4));
        var wide = size.X / FrameCost.Moments;
        var pointed = ImGui.IsItemHovered() ? Math.Clamp((int)((ImGui.GetMousePos().X - at.X) / wide), 0, FrameCost.Moments - 1) : -1;
        Span<double> of = stackalloc double[Groups.Length + 1];
        for (var i = 0; i < FrameCost.Moments; i++)
        {
            var (left, right) = (at.X + MathF.Round(wide * i), at.X + MathF.Round(wide * (i + 1)));
            if (i == pointed)
                dl.AddRectFilled(new Vector2(left, at.Y), new Vector2(right, at.Y + size.Y), Theme.Alpha(t.Ink, 0.35f));
            if (cost.At(i).Milliseconds <= 0)
                continue;
            of.Clear();
            for (var p = 0; p < (int)Part.Settings; p++)
                of[GroupOf[p]] += cost.At(i, (Part)p);
            var under = 0d;
            for (var g = 0; g < of.Length; g++)
            {
                var (low, high) = (size.Y * (float)(1 - (under / top)), size.Y * (float)(1 - ((under + of[g]) / top)));
                under += of[g];
                if (low - high > 0.1f)
                    dl.AddRectFilled(new Vector2(left, at.Y + high), new Vector2(right, at.Y + low), GroupColour(g));
            }
        }

        UI.Draw.Text(at + new Vector2(UI.Draw.Px(6), UI.Draw.Px(3)), t.Dim, $"{top:0.0} ms");
        if (pointed >= 0 && cost.At(pointed) is { Milliseconds: > 0 } m)
            UI.Draw.Tip(
                $"{m.Milliseconds:0.00} ms"
                    + (m.Whole > 0 ? $" of a {m.Whole:0} ms frame" : "")
                    + string.Concat(
                        Drawing
                            .Concat(Behind)
                            .Select(p => (p.Name, Took: cost.At(pointed, p.Part)))
                            .Where(p => p.Took >= 0.005)
                            .OrderByDescending(p => p.Took)
                            .Take(4)
                            .Select(p => $"\n{p.Name} {p.Took:0.00}")
                    )
            );
    }
}
