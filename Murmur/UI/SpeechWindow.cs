using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

// What is said in a minimised popout, as speech bubbles from its button.
public sealed class SpeechWindow : Window
{
    private readonly Plugin plugin;
    private readonly PanelWindow popout;
    private IDisposable? style;
    private DateTime lastDraw;
    private float widest;
    private bool onLeft;
    private Vector2 tip;

    public SpeechWindow(Plugin plugin, PanelWindow popout)
        : base(
            $"###MurmurSpeech{popout.Dock.Id}",
            ImGuiWindowFlags.NoDecoration
                | ImGuiWindowFlags.NoBackground
                | ImGuiWindowFlags.NoMove
                | ImGuiWindowFlags.NoFocusOnAppearing
                | ImGuiWindowFlags.NoNav
                | ImGuiWindowFlags.NoSavedSettings
                | ImGuiWindowFlags.NoDocking
        )
    {
        (this.plugin, this.popout) = (plugin, popout);
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    private static float Tail => UI.Draw.Px(7);

    private static float Gap => UI.Draw.Px(4);

    private List<PreviewWindow.Note> Notes => plugin.Previews.Spoken(popout.Dock.Id);

    public override bool DrawConditions()
    {
        if (!popout.Dock.Small || !plugin.Config.SpeechBubbles)
            plugin.Previews.Silent(popout.Dock.Id);
        return popout.DrawConditions() && Notes.Count > 0;
    }

    public override void PreDraw()
    {
        var button = UI.Draw.Px(34);
        var middle = popout.At + new Vector2(button / 2, popout.DrawnSize.Y - (button / 2));
        var screen = Screens.Of(popout.At, popout.DrawnSize);
        var (left, right) = (middle.X - screen.Pos.X, screen.Pos.X + screen.Size.X - middle.X);
        onLeft = right < Most + button && left > right;
        tip = middle + new Vector2((button / 2 + UI.Draw.Px(3)) * (onLeft ? -1 : 1), 0);
        var (count, tall) = (Notes.Count, PreviewWindow.Tall);
        var size = new Vector2(widest + Tail, (count * tall) + ((count - 1) * Gap));
        ImGui.SetNextWindowSize(size, ImGuiCond.Always);
        ImGui.SetNextWindowPos(new Vector2(onLeft ? tip.X - size.X : tip.X, MathF.Round(middle.Y + (tall / 2) - size.Y)), ImGuiCond.Always);
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero).Push(ImGuiStyleVar.WindowMinSize, Vector2.One)
        );
    }

    private static float Most => UI.Draw.Px(300);

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public override void Draw()
    {
        using var _ = plugin.Cost.Of(Part.Pills);
        var now = plugin.Previews.Now();
        var since = now - lastDraw is var d && d > TimeSpan.Zero && d < TimeSpan.FromSeconds(0.5) ? d.TotalSeconds : 0;
        lastDraw = now;
        var (at, notes, wide) = (ImGui.GetWindowPos(), Notes, 0f);
        for (var i = 0; i < notes.Count; i++)
        {
            ImGui.SetCursorScreenPos(at + new Vector2(onLeft ? 0 : Tail, i * (PreviewWindow.Tall + Gap)));
            // Only the newest one is right next to the button.
            var last = i == notes.Count - 1;
            wide = Math.Max(wide, plugin.Previews.DrawNote(notes[i], Most, since, onLeft ? at.X + widest : null, last ? tip : null));
        }
        widest = wide;
        plugin.Previews.Drop(popout.Dock.Id);
    }
}
