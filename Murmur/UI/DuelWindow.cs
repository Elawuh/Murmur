using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;

namespace Murmur.UI;

public sealed class DuelWindow : Window
{
    private readonly Plugin plugin;
    private IDisposable? style;
    private DateTime rolledAt;
    private readonly RollLog log = new();
    public Func<(string Name, string World)?> Targeted = () =>
        Svc.Targets.Target is IPlayerCharacter p ? (p.Name.TextValue, p.HomeWorld.ValueNullable?.Name.ExtractText() ?? "") : null;

    public Duel? Duel { get; private set; }

    public DuelWindow(Plugin plugin)
        : base("Death roll###MurmurDuel")
    {
        this.plugin = plugin;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    public void Open((string Name, string World)? who = null)
    {
        who ??= Targeted();
        if (who is { } w && w.Name != plugin.PlayerName && w.Name != Duel?.Name)
            Pick(w.Name, w.World);
        else if (!IsOpen)
            CatchUp();
        IsOpen = true;
    }

    public void OpenOrClose()
    {
        if (IsOpen)
            IsOpen = false;
        else
            Open();
    }

    private void Pick(string name, string world)
    {
        Duel = new Duel(name, world, plugin.Config.DuelStart);
        CatchUp();
    }

    private void CatchUp()
    {
        if (Duel is { } d && log.With(d.Name, DateTime.UtcNow) is { Count: > 0 } game)
            d.Resume(game);
    }

    public bool OnRoll(Roll r)
    {
        log.Add(r, DateTime.UtcNow);
        if (!IsOpen || Duel is null || !Duel.Add(r))
            return false;
        if (r.Mine)
            rolledAt = default;
        return true;
    }

    public override bool DrawConditions() => ChatWindow.GameReady;

    public override void PreDraw()
    {
        BgAlpha = Math.Max(0.6f, plugin.Config.Opacity);
        Flags =
            ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoFocusOnAppearing;
        (Size, SizeCondition) = (UI.Draw.WindowSize(280, 200), ImGuiCond.FirstUseEver);
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = UI.Draw.WindowSize(250, 185),
            MaximumSize = UI.Draw.WindowSize(700, 500),
        };
        ImGui.SetNextWindowPos(
            plugin.Window.At + new Vector2(plugin.Window.Width + plugin.Panels.Beside(DockSide.Right) + UI.Draw.Px(38), 0),
            ImGuiCond.FirstUseEver
        );
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii
                .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(6)))
                .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)))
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
        var t = plugin.Theme;
        var side = UI.Draw.Px(20);
        var width = ImGui.GetWindowWidth();
        var top = ImGui.GetWindowPos();
        UI.Draw.Icon(FontAwesomeIcon.Dice, top + new Vector2(UI.Draw.Px(19), UI.Draw.Px(14)), t.Accent, UI.Draw.Px(13));
        UI.Draw.Text(top + new Vector2(UI.Draw.Px(32), UI.Draw.Px(14) - (ImGui.GetTextLineHeight() / 2)), t.Ink, "Death roll");
        ImGui.SetCursorPos(new Vector2(width - side - UI.Draw.Px(5), UI.Draw.Px(4)));
        if (UI.Draw.IconButton("close", FontAwesomeIcon.Times, "Close", side, UI.Draw.Px(12), t.Dim, t.Raise))
            IsOpen = false;
        ImGui.SetCursorPos(new Vector2(UI.Draw.Px(10), UI.Draw.Px(30)));
        if (Duel is { } d)
            Play(d);
        else
            Choose();
    }

    private void Choose()
    {
        ImGui.TextDisabled("Who are you rolling against?");
        if (Targeted() is { } target && target.Name != plugin.PlayerName)
        {
            if (Button(Names.Mask.On ? "My target" : "My target: " + target.Name, true, ImGui.GetContentRegionAvail().X))
                Pick(target.Name, target.World);
        }
        else
            ImGui.TextUnformatted("Target someone, or pick a name:");

        using var list = ImRaii.Child("people", ImGui.GetContentRegionAvail(), false, ImGuiWindowFlags.NoBackground);
        if (!list)
            return;
        foreach (var (name, world) in plugin.Store.People.Take(20).ToList())
        {
            using var c = ImRaii.PushColor(ImGuiCol.Text, plugin.Config.NameColours ? plugin.Theme.NameColour(name) : plugin.Theme.Ink);
            if (UI.Draw.Option(Names.Person(name, world), name + world))
                Pick(name, world);
        }
    }

    private void Play(Duel d)
    {
        var t = plugin.Theme;
        var first = Names.Short(d.Name, d.World);
        if (!Names.Mask.On)
            d.Called = first;
        var full = ImGui.GetContentRegionAvail().X;

        var score = $"{d.Won} : {d.Lost}";
        ImGui.TextUnformatted("You");
        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Text, t.Accent))
            ImGui.TextUnformatted(score);
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Your wins and theirs");
        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Text, NameColour(d.Name)))
            UI.Draw.Words(UI.Draw.Fit(Names.Person(d.Name, d.World), full - UI.Draw.Px(125)));
        ImGui.SameLine(ImGui.GetWindowWidth() - ImGui.CalcTextSize("Change").X - UI.Draw.Px(20));
        if (ImGui.SmallButton("Change"))
        {
            Duel = null;
            return;
        }

        Bars(
            d,
            new Vector2(
                full,
                Math.Max(
                    UI.Draw.Px(44),
                    ImGui.GetContentRegionAvail().Y - (ImGui.GetFrameHeight() * 2) - ImGui.GetTextLineHeight() - UI.Draw.Px(17)
                )
            )
        );

        var waiting = DateTime.UtcNow - rolledAt < TimeSpan.FromSeconds(3);
        var (say, colour) = d switch
        {
            { Note.Length: > 0 } => (Names.Mask.Text(d.Note, Mask.Kind.Talk), t.Colour(Convs.Alerts)),
            { Over: true } => d.Rolls[^1].Mine
                ? ("You rolled 1. You lose.", t.Accent)
                : ($"{first} rolled 1. You win!", t.Colour(Convs.Novice)),
            { Rolls.Count: 0 } => ("Either of you can roll first", t.Dim),
            { MyTurn: true } => ($"Your turn, out of {d.Next}", t.Ink),
            _ => ($"Waiting for {first} to roll out of {d.Next}", t.Dim),
        };
        using (ImRaii.PushColor(ImGuiCol.Text, colour))
            UI.Draw.Words(UI.Draw.Fit(say, full));

        var fresh = d.Rolls.Count == 0 || d.Over;
        ImGui.SetNextItemWidth(full - (fresh ? UI.Draw.Px(88) : 0));
        using (var pick = ImRaii.Combo("##how", How(plugin.Config.DuelWith)))
        {
            if (pick)
            {
                foreach (var how in Ways())
                {
                    if (ImGui.Selectable(How(how), how == plugin.Config.DuelWith))
                    {
                        plugin.Config.DuelWith = how;
                        plugin.SavePlaces();
                    }
                }
            }
        }

        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Only changes how you roll");
        if (fresh)
        {
            ImGui.SameLine();
            ImGui.TextDisabled("from");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
            var from = d.Start;
            if (ImGui.InputInt("##from", ref from, 0, 0))
                d.Start = Math.Clamp(from, Duel.Lowest, Duel.Highest);
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                plugin.Config.DuelStart = d.Start;
                plugin.SavePlaces();
            }
        }

        var again = d.Rolls.Count > 0 && !d.Over;
        var room = again ? full - ImGui.CalcTextSize("New game").X - UI.Draw.Px(22) : full;
        if (Button(d.Over ? $"Again: roll {d.Next}" : $"Roll {d.Next}", d.MyTurn && !waiting, room))
            RollNow(d);
        if (!again)
            return;
        ImGui.SameLine();
        if (ImGui.Button("New game"))
        {
            log.Clear();
            d.NewGame();
        }
    }

    private void RollNow(Duel d)
    {
        rolledAt = DateTime.UtcNow;
        if (plugin.Outbox.Send(Command(plugin.Config.DuelWith, d.Next), Target.Say) is { } problem)
            Svc.Log.Warning("Could not roll: {Problem}", problem);
    }

    // The game rolls out of 999 when no number is given.
    public static string Command(string how, int limit) =>
        how.Length > 0 ? $"/dice {how} {limit}"
        : limit == Core.Duel.Highest ? "/random"
        : $"/random {limit}";

    private IEnumerable<string> Ways() =>
        new[] { "", "party", "alliance", "freecompany", "pvpteam" }.Concat(
            plugin.Linkshells.Select(c => (c[0] == 'c' ? "cwlinkshell" : "linkshell") + c[2])
        );

    private static string How(string how) =>
        how switch
        {
            "" => "Nearby (/random)",
            "party" => "Party (/dice)",
            "alliance" => "Alliance (/dice)",
            "freecompany" => "Free Company (/dice)",
            "pvpteam" => "PvP Team (/dice)",
            _ => Names.Of((how[0] == 'c' ? "cw" : "ls") + how[^1]) + " (/dice)",
        };

    private void Bars(Duel d, Vector2 size)
    {
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        dl.AddRectFilled(at, at + size, Theme.Alpha(t.Raise, 0.5f), UI.Draw.Px(6));
        if (d.Rolls.Count == 0)
            return;
        var step = UI.Draw.Px(32);
        var pad = UI.Draw.Px(6);
        var shown = d.Rolls.TakeLast(Math.Max(1, (int)((size.X - (pad * 2)) / step))).ToList();
        var label = UI.Draw.Size("0", true).Y;
        var room = size.Y - label - (pad * 1.5f);
        var most = MathF.Sqrt(Math.Max(1, shown.Max(r => r.Value)));
        for (var i = 0; i < shown.Count; i++)
        {
            var (mine, value) = shown[i];
            var h = Math.Max(UI.Draw.Px(3), MathF.Round(MathF.Sqrt(value) / most * room));
            var x = at.X + pad + (i * step);
            var foot = at.Y + size.Y - UI.Draw.Px(4);
            dl.AddRectFilled(
                new Vector2(x, foot - h),
                new Vector2(x + step - UI.Draw.Px(4), foot),
                mine ? t.Accent : NameColour(d.Name),
                UI.Draw.Px(3)
            );
            var s = value.ToString();
            UI.Draw.Text(new Vector2(x + ((step - UI.Draw.Px(4) - UI.Draw.Size(s, true).X) / 2), foot - h - label - 1), t.Ink, s, true);
        }
    }

    private uint NameColour(string name)
    {
        var c = plugin.Config.NameColours ? plugin.Theme.NameColour(name) : plugin.Theme.Colour(Convs.Party);
        var apart = 0;
        for (var i = 0; i < 24; i += 8)
            apart += Math.Abs((int)((c >> i) & 255) - (int)((plugin.Theme.Accent >> i) & 255));
        return apart < 110 ? plugin.Theme.Colour(Convs.Party) : c;
    }

    private bool Button(string label, bool on, float width)
    {
        var t = plugin.Theme;
        using var off = ImRaii.Disabled(!on);
        using var c = ImRaii
            .PushColor(ImGuiCol.Button, t.Accent, on)
            .Push(ImGuiCol.ButtonHovered, Theme.Mix(t.Accent, t.Ink, 0.15f), on)
            .Push(ImGuiCol.ButtonActive, t.Accent, on)
            .Push(ImGuiCol.Text, t.On, on);
        return ImGui.Button(label, new Vector2(width, 0)) && on;
    }
}
