using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace Murmur.UI;

public sealed partial class SettingsWindow : Window
{
    private readonly Plugin plugin;
    private IDisposable? style;
    private string newWord = "";
    private bool confirmDelete;
    private string editing = "";
    private bool confirmTab;

    private static readonly FontAwesomeIcon[] Icons =
    [
        FontAwesomeIcon.Star,
        FontAwesomeIcon.Heart,
        FontAwesomeIcon.Comments,
        FontAwesomeIcon.Users,
        FontAwesomeIcon.Shield,
        FontAwesomeIcon.Crown,
        FontAwesomeIcon.Bolt,
        FontAwesomeIcon.Fire,
        FontAwesomeIcon.Moon,
        FontAwesomeIcon.Sun,
        FontAwesomeIcon.Leaf,
        FontAwesomeIcon.Paw,
        FontAwesomeIcon.Cat,
        FontAwesomeIcon.Feather,
        FontAwesomeIcon.Gem,
        FontAwesomeIcon.Coins,
        FontAwesomeIcon.Dice,
        FontAwesomeIcon.Music,
        FontAwesomeIcon.GlassCheers,
        FontAwesomeIcon.Coffee,
        FontAwesomeIcon.Map,
        FontAwesomeIcon.Hammer,
        FontAwesomeIcon.Book,
        FontAwesomeIcon.Bookmark,
    ];

    public SettingsWindow(Plugin plugin)
        : base("Murmur settings###MurmurSettings", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse) => this.plugin = plugin;

    private readonly Dictionary<string, float> tall = [];

    private static float Tallest => ImGui.GetMainViewport().Size.Y * 0.88f;

    public override void PreDraw()
    {
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = Vector2.One,
            MaximumSize = new Vector2(9999, Tallest / Math.Max(0.1f, ImGuiHelpers.GlobalScale)),
        };
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii
                .PushStyle(ImGuiStyleVar.FramePadding, new Vector2(UI.Draw.Px(4), UI.Draw.Px(3)))
                .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(8), UI.Draw.Px(4)))
                .Push(ImGuiStyleVar.ItemInnerSpacing, new Vector2(UI.Draw.Px(4)))
                .Push(ImGuiStyleVar.IndentSpacing, UI.Draw.Px(21))
        );
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public override void OnClose() => confirmDelete = confirmTab = false;

    public override void OnOpen() => find = "";

    private void Check(string label, ref bool value, string help = "", Action? changed = null)
    {
        Learn(label, help);
        if (ImGui.Checkbox(label, ref value))
        {
            changed?.Invoke();
            plugin.Save();
        }
        PointAt(label);
        if (help.Length > 0 && ImGui.IsItemHovered())
            UI.Draw.Tip(help);
    }

    private void Label(string s)
    {
        Learn(s);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(s);
        PointAt(s);
        ImGui.SameLine(UI.Draw.Px(130));
    }

    private void Section(string name)
    {
        section = name;
        Learn(name);
        ImGui.Dummy(new Vector2(0, UI.Draw.Px(4)));
        ImGui.TextDisabled(name);
        PointAt(name);
        ImGui.Separator();
    }

    private bool Button(string label)
    {
        Learn(label);
        var hit = ImGui.Button(label);
        PointAt(label);
        return hit;
    }

    private void Slider(string label, ref int value, int min, int max, string format)
    {
        Label(label);
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        if (ImGui.SliderInt("##" + label, ref value, min, max, format))
            value = Math.Clamp(value, min, max);
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
    }

    private void Number(string label, ref int value, int max, int step, string unit)
    {
        Label(label);
        ImGui.SetNextItemWidth(UI.Draw.Px(110));
        ImGui.InputInt("##" + label, ref value, step);
        value = Math.Clamp(value, 0, max);
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
        ImGui.SameLine();
        ImGui.TextDisabled(unit);
    }

    private void NeedsChat2Off()
    {
        if (plugin.OtherChatActive)
            ImGui.TextDisabled("Doesn't work while Chat 2 is on.");
    }

    private bool Choice(string label, bool on)
    {
        using var c = ImRaii
            .PushColor(ImGuiCol.Button, plugin.Theme.Accent, on)
            .Push(ImGuiCol.ButtonHovered, plugin.Theme.Accent, on)
            .Push(ImGuiCol.Text, plugin.Theme.On, on);
        return ImGui.Button(label);
    }

    public override void Draw()
    {
        var from = Core.FrameCost.Now;
        DrawPages();
        plugin.Cost.Add(from - Core.FrameCost.Now);
    }

    private void DrawPages()
    {
        var c = plugin.Config;
        ImGui.Dummy(new Vector2(UI.Draw.Px(500), 0));
        if (Searching(c))
            return;
        using var tabs = ImRaii.TabBar("tabs");
        if (!tabs)
            return;
        var to = open;
        foreach (var (name, draw) in Pages)
            Page(name, draw, name == to);
        open = "";

        void Page(string name, Action<Configuration> draw, bool select)
        {
            using var t = ImRaii.TabItem(name, select ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None);
            if (!t)
                return;
            drawing = name;
            // A page taller than the screen scrolls below the tabs.
            var most = Tallest - ImGui.GetCursorPosY() - ImGui.GetStyle().WindowPadding.Y;
            var size = new Vector2(Math.Max(UI.Draw.Px(500), ImGui.GetContentRegionAvail().X), most);
            if (tall.GetValueOrDefault(name) <= most)
            {
                Measured();
                return;
            }
            using var scroll = ImRaii.Child(name, size, false, ImGuiWindowFlags.NoBackground);
            if (scroll)
                Measured();

            void Measured()
            {
                var top = ImGui.GetCursorPosY();
                draw(c);
                tall[name] = ImGui.GetCursorPosY() - top;
            }
        }
    }

    // A list that has grown long scrolls by itself, so what's below it stays in reach.
    private void LongList(string name, Action draw)
    {
        var most = UI.Draw.Px(190);
        if (tall.GetValueOrDefault(name) <= most)
        {
            Measured();
            return;
        }

        using var scroll = ImRaii.Child(name, new Vector2(ImGui.GetContentRegionAvail().X, most), false, ImGuiWindowFlags.NoBackground);
        if (scroll)
            Measured();

        void Measured()
        {
            var top = ImGui.GetCursorPosY();
            draw();
            tall[name] = ImGui.GetCursorPosY() - top;
        }
    }

    private void StartOwn(Configuration c)
    {
        if (c.MyTheme.Bg == 0)
            c.MyTheme = plugin.Theme.Copy();
        c.Theme = Theme.OwnName;
        plugin.Restyle();
        plugin.Save();
    }

    private static void Flow(ref float used, string label, float line)
    {
        var w = ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2) + ImGui.GetStyle().ItemSpacing.X;
        if (used > 0 && used + w < line)
            ImGui.SameLine();
        else
            used = 0;
        used += w;
    }

    private string? oldChat;
    private bool importing;

    private void ImportPart(Configuration c)
    {
        oldChat ??= string.Join(" and ", plugin.OldChat.Found());
        if (oldChat.Length == 0 || !c.SaveHistory || plugin.Character.Length == 0)
            return;
        ImGui.Spacing();
        using (ImRaii.Disabled(plugin.OldChat.Busy))
            if (Button("Import older chat"))
                plugin.ImportOldChat();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip(
                $"From {oldChat}: what they saved for this character before Murmur did.\nTheir own files stay as they are."
                    + (
                        c.HistoryDays > 0 || c is { TellsApart: true, TellDays: > 0 }
                            ? "\nOnly as far back as you keep it, as set above."
                            : ""
                    )
            );
        if (plugin.OldChat.Status is { Length: > 0 } status)
        {
            ImGui.SameLine();
            ImGui.TextDisabled(status);
        }

        // The new days can be scrolled to and searched at once.
        if (importing && !plugin.OldChat.Busy)
        {
            plugin.Older.Forget();
            plugin.Logs.Reload();
        }
        importing = plugin.OldChat.Busy;
    }

    private void HistoryPage(Configuration c)
    {
        Check("Save chat", ref c.SaveHistory, "Saved on this PC only, including unsent drafts.");
        Number("Keep for", ref c.HistoryDays, 3650, 1, "days (0 = forever)");
        Check("Keep tells for longer or shorter", ref c.TellsApart, "Older messages are removed when the game starts.");
        if (c.TellsApart)
            Number("Keep tells for", ref c.TellDays, 3650, 1, "days (0 = forever)");
        Number("Load at login", ref c.LoadLines, 10000, 100, "messages");

        ImportPart(c);
        ImGui.Spacing();
        if (Button("Open chat logs"))
            plugin.Logs.OpenLogs();
        ImGui.SameLine();
        if (!confirmDelete)
        {
            if (Button("Delete saved chat"))
                confirmDelete = true;
            return;
        }

        ImGui.NewLine();
        ImGui.TextUnformatted("Delete saved chat for all characters? This can't be undone.");
        if (Choice("Delete", true))
        {
            plugin.OldChat.Cancel();
            plugin.History.DeleteAll();
            plugin.Store.Clear();
            plugin.CloseSearches();
            c.Drafts.Clear();
            plugin.Save();
            plugin.Logs.Reload();
            confirmDelete = false;
        }
        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
            confirmDelete = false;
    }
}
