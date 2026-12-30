using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

// Shown once to someone who has just installed Murmur.
public sealed class StartWindow : Window
{
    private static readonly (float Pt, string Name)[] Sizes = [(9.6f, "Small"), (12, "Normal"), (14, "Large"), (18, "Huge")];

    private readonly Plugin plugin;
    private IDisposable? style;

    public StartWindow(Plugin plugin)
        : base("Welcome to Murmur###MurmurStart")
    {
        this.plugin = plugin;
        IsOpen = plugin.Config.Welcome;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    public override bool DrawConditions() => ChatWindow.GameReady;

    public override void PreDraw()
    {
        BgAlpha = 0.97f;
        Flags =
            ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.AlwaysAutoResize
            | ImGuiWindowFlags.NoSavedSettings;
        ImGui.SetNextWindowPos(ImGui.GetMainViewport().GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f));
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii
                .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(16), UI.Draw.Px(12)))
                .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(7)))
        );
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public override void Draw()
    {
        using var _ = plugin.Cost.Of(Part.OtherWindows);
        var c = plugin.Config;
        UI.Draw.Words("Welcome to Murmur", plugin.Theme.Accent);
        ImGui.Spacing();

        Label("Layout");
        Choose("Blocks", c.Layout == Layout.Blocks, () => c.Layout = Layout.Blocks);
        ImGui.SameLine();
        Choose("Rows", c.Layout == Layout.Rows, () => c.Layout = Layout.Rows);

        Label("Text size");
        var now = Sizes.MinBy(s => Math.Abs(s.Pt - c.FontSizePt));
        foreach (var size in Sizes)
        {
            Choose(size.Name, size == now, () =>
            {
                c.FontSizePt = size.Pt;
                plugin.RebuildFont();
            });
            ImGui.SameLine();
        }

        ImGui.NewLine();
        Label("The game's chat");
        Choose("Keep", !c.HideNative, () => c.HideNative = false);
        ImGui.SameLine();
        Choose("Hide", c.HideNative, () => c.HideNative = true);
        ImGui.TextDisabled(plugin.OtherChatActive ? "It can't be hidden while Chat 2 is on." : "It comes back whenever Murmur is off.");

        ImGui.Spacing();
        if (ImGui.Button("More settings"))
        {
            Done();
            plugin.Settings.IsOpen = true;
        }

        ImGui.SameLine();
        if (Button("Start chatting", true))
            Done();
    }

    private void Done()
    {
        IsOpen = plugin.Config.Welcome = false;
        plugin.Save();
    }

    private static void Label(string text)
    {
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(text);
        ImGui.SameLine(UI.Draw.Px(140));
    }

    private void Choose(string label, bool on, System.Action pick)
    {
        if (!Button(label, on) || on)
            return;
        pick();
        plugin.Save();
    }

    private bool Button(string label, bool lit)
    {
        using var c = ImRaii
            .PushColor(ImGuiCol.Button, plugin.Theme.Accent, lit)
            .Push(ImGuiCol.ButtonHovered, plugin.Theme.Accent, lit)
            .Push(ImGuiCol.Text, plugin.Theme.On, lit);
        return ImGui.Button(label);
    }
}
