using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed class SpellMarks(Plugin plugin)
{
    private string last = "";
    private double typedAt;
    private SpellText.Word word;
    private (Vector2 At, float Tall) spot;

    public unsafe Fix? Draw(string label, string shown, int caret, bool active, Vector2 padding)
    {
        if (!plugin.Config.Spelling)
            return null;
        if (last != shown)
            (last, typedAt) = (shown, ImGui.GetTime());
        var id = ImGui.GetID(label);
        var name =
            $"{System.Text.Encoding.UTF8.GetString(System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(ImGuiP.GetCurrentWindow().Handle->Name))}/{label}_{id:X8}";
        var box = ImGuiP.FindWindowByName(name);
        // Off the edge of the screen the box isn't drawn at all, and drawing on what is left of it crashes the game.
        if (!box.IsNull && box.Active)
        {
            var from = box.Pos + padding - box.Scroll;
            var (min, max) = (box.InnerClipRect.Min, box.InnerClipRect.Max);
            var hover = ImGui.IsMouseHoveringRect(min, max, false) && ImGui.IsItemHovered();
            var line = ImGui.GetTextLineHeight();
            var dl = box.DrawList;
            dl.PushClipRect(min, max + new Vector2(0, UI.Draw.Px(2)));
            foreach (var w in plugin.Spelling.Find(shown.Replace('\n', ' ')))
            {
                if (active && caret >= w.Start && caret <= w.End && ImGui.GetTime() - typedAt < 1)
                    continue;
                var start = w.Start == 0 ? 0 : shown.LastIndexOf('\n', w.Start - 1) + 1;
                var row = shown.AsSpan(0, start).Count('\n');
                var x = ImGui.CalcTextSize(shown[start..w.Start]).X;
                var at = UI.Draw.Round(from + new Vector2(x, row * line));
                var wide = ImGui.CalcTextSize(w.Text).X;
                if (at.Y + line < min.Y || at.Y > max.Y)
                    continue;
                var dot = Math.Max(1, UI.Draw.Px(1.5f));
                var y = at.Y + line - dot;
                var colour = Theme.Alpha(
                    plugin.Theme.Colour(Convs.Alerts, Dalamud.Game.Text.XivChatType.ErrorMessage),
                    ImGui.GetStyle().Alpha
                );
                for (var d = 0f; d < wide; d += dot * 2)
                    dl.AddRectFilled(new Vector2(at.X + d, y), new Vector2(at.X + d + dot, y + dot), colour);
                if (
                    hover
                    && ImGui.IsMouseClicked(ImGuiMouseButton.Right)
                    && ImGui.IsMouseHoveringRect(at, at + new Vector2(wide, line), false)
                )
                {
                    (word, spot) = (w, (at, line));
                    ImGui.OpenPopup("spelling");
                }
            }

            dl.PopClipRect();
        }

        return Menu();
    }

    public string? Apply(string text, Fix f) =>
        f.Start + f.Length <= text.Length && text.AsSpan(f.Start, f.Length).SequenceEqual(word.Text)
            ? text[..f.Start] + f.With + text[(f.Start + f.Length)..]
            : null;

    private Fix? Menu()
    {
        using var style = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(8)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)));
        if (ImGui.IsPopupOpen("spelling"))
        {
            var above = spot.At.Y - Screens.Of(spot.At, Vector2.Zero).Pos.Y > ImGui.GetTextLineHeight() * 14;
            ImGui.SetNextWindowPos(
                spot.At + new Vector2(0, above ? -UI.Draw.Px(5) : spot.Tall + UI.Draw.Px(5)),
                ImGuiCond.Always,
                new Vector2(0, above ? 1 : 0)
            );
        }

        using var popup = ImRaii.Popup("spelling");
        if (!popup)
            return null;
        Fix? fix = null;
        var ideas = plugin.Spelling.Suggest(word.Text);
        if (ideas is null)
            ImGui.TextDisabled("Looking…");
        else if (ideas.Count == 0)
            ImGui.TextDisabled("No suggestions");
        else
            foreach (var s in ideas)
                if (ImGui.Selectable(s))
                    fix = new Fix(word.Start, word.Text.Length, s);
        ImGui.Separator();
        if (ImGui.Selectable($"Add \"{word.Text}\" to my words"))
        {
            plugin.Config.OwnWords.Add(word.Text);
            plugin.Save();
            plugin.Spelling.Refresh();
            fix = new Fix(word.Start, word.Text.Length, word.Text);
        }

        return fix;
    }

    public readonly record struct Fix(int Start, int Length, string With);
}
