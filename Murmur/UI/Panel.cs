using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

public sealed class Panel
{
    private readonly Plugin plugin;
    private readonly StreamView stream;
    private readonly SideList? list;
    private int drawn = -10;

    public string Conv { get; }
    public ChatInput Input { get; }
    public ChatSearch Search { get; }
    public ToolRow Row { get; }

    public bool CanType => list is null && plugin.Config.PanelInput && Input.Settled();

    public bool Typing => !plugin.Config.NoTextBox.Contains(Conv) && CanType;

    public float Beyond => stream.Beyond;
    public bool TakesMouse => stream.TakesMouse;

    // By frames and not by time, as what comes right after going to another tab wasn't seen.
    public bool Showing => ImGui.GetFrameCount() - drawn <= 2;

    public Panel(Plugin plugin, string conv)
    {
        this.plugin = plugin;
        Conv = conv;
        list = Convs.IsSide(conv) ? new SideList(plugin) : null;
        stream = new StreamView(plugin, "stream");
        (Search, Row) = (new ChatSearch(plugin, conv), new ToolRow(plugin));
        Input = new ChatInput(plugin, conv, stream.ScrollToEnd);
    }

    public void ToggleBox()
    {
        if (!plugin.Config.NoTextBox.Remove(Conv))
        {
            plugin.Config.NoTextBox.Add(Conv);
            Input.Rest();
        }

        plugin.SavePlaces();
    }

    public void GoTo(ChatMessage m)
    {
        Search.Close();
        stream.GoTo(m);
    }

    public void OnReceived(ChatMessage m)
    {
        if (!Showing || Search.On || !plugin.Store.Covers(Conv, m.Conv, m.Kind))
            return;
        if (m.Mine)
            stream.NewFrom = null;
        else if (stream.Missed(m))
            stream.NewFrom = m;
    }

    public void Draw(Vector2 size, float head, float fade)
    {
        drawn = ImGui.GetFrameCount();
        if (list is not null)
        {
            var at = ImGui.GetWindowPos();
            var view = Screens.Of(at, size);
            var left = at.X + (size.X / 2) > view.Pos.X + (view.Size.X / 2);
            list.Draw(Conv, new Vector2(0, head), size - new Vector2(0, head), fade, (left ? at.X : at.X + size.X, left), false);
            return;
        }

        if (plugin.Store.MarkRead(Conv) is { } first)
            stream.NewFrom = first;
        if (size.X < UI.Draw.Px(70))
            return;
        var typing = Typing;
        stream.Box = typing ? Input : null;
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        var below = typing ? Input.Height(size.X) : UI.Draw.Px(4);
        ImGui.SetCursorPos(new Vector2(0, head));
        var area = new Vector2(size.X, Math.Max(UI.Draw.Px(20), size.Y - head - below));
        if (!Search.DrawFound(stream, area))
            stream.Draw(
                area,
                Conv,
                plugin.Older.With(Conv),
                plugin.Store.Version(Conv),
                Convs.IsTab(Conv) || Conv == Convs.Pinned,
                "Nothing here yet"
            );
        if (!typing)
            return;
        ImGui.SetCursorPos(new Vector2(0, Math.Max(head + UI.Draw.Px(20), size.Y - below)));
        using (ImRaii.PushStyle(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * Math.Max(0.001f, fade)))
            Input.Draw(size.X, fade);
    }
}
