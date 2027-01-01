using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

// A line where messages of muted people would be. A click shows them.
public sealed partial class StreamView
{
    private sealed class Run(bool open)
    {
        public readonly bool Open = open;
        public readonly List<ChatMessage> All = [];
    }

    private readonly HashSet<ChatMessage> unmuted = [];

    // Those after the last block.
    private Run? waiting;

    private bool MarksMuted =>
        plugin.Config.MutedLine && !written && !lookup && tidy && sketched is null && key.Conv is not (Convs.Pinned or Convs.Battle);

    // Whether it stays hidden, and the run of muted messages that it belongs to.
    private (bool Hidden, Run? In) Muted(ChatMessage m)
    {
        if (!Hidden(m))
            return (false, null);
        if (m.Translation is not null || !MarksMuted || (plugin.HidesTells && Convs.IsTell(m.Conv)) || !plugin.IsMutedPerson(m))
            return (true, null);
        // More of them goes on with what was opened.
        if (waiting is null && blocks.Count > 0 && blocks[^1].Of is { } open)
        {
            unmuted.Add(m);
            open.All.Add(m);
            return (false, open);
        }

        if (waiting is null && unmuted.Contains(m))
            return (false, new Run(true) { All = { m } });
        (waiting ??= new Run(false)).All.Add(m);
        return (true, waiting);
    }

    private float DrawMuted(Run run, float y, float gap, bool seen)
    {
        if (seen)
        {
            var text = run.All.Count == 1 ? "1 muted message" : $"{run.All.Count} muted messages";
            var size = new Vector2(UI.Draw.Px(16) + UI.Draw.Size(text, true).X, NewLine);
            ImGui.SetCursorPos(new Vector2(UI.Draw.Px(8), y));
            var at = ImGui.GetCursorScreenPos();
            ImGui.PushID(run.All[0].GetHashCode());
            var click = ImGui.InvisibleButton("muted", size);
            ImGui.PopID();
            var hover = ImGui.IsItemHovered();
            if (hover)
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var (colour, mid) = (hover ? plugin.Theme.Ink : plugin.Theme.Dim, MathF.Round(at.Y + (NewLine / 2)));
            UI.Draw.Icon(
                run.Open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight,
                new Vector2(at.X + UI.Draw.Px(5), mid),
                colour,
                UI.Draw.Px(8)
            );
            UI.Draw.Text(new Vector2(at.X + UI.Draw.Px(14), UI.Draw.Top(mid, true)), colour, text, true);
            if (click)
            {
                if (run.Open)
                    unmuted.ExceptWith(run.All);
                else
                    unmuted.UnionWith(run.All);
                // All of it is laid out again with the next frame.
                key.Stamp = -1;
            }
        }

        return y + NewLine + gap;
    }
}
