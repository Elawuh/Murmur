using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;
using Murmur.Text;

namespace Murmur.UI;

public sealed class Picker(Plugin plugin, ChatInput input)
{
    private const string Kept = "Favourites",
        Often = "Often used";

    private static readonly string[] Tabs = ["Emoji", "Emotes", "Phrases", "Macros", "Plugins", "Symbols"];
    private int tab;
    private string query = "";
    private bool open,
        focusSearch;
    private (int Tab, string Query) cached = (-1, "");
    private List<EmojiEntry> emoji = [];
    private List<EmoteInfo> emotes = [];
    private readonly HashSet<uint> locked = [];
    private PluginIcon? plays;
    private readonly Dictionary<int, string> heads = [];
    private List<Phrase> phrases = [];
    private List<MacroInfo> macros = [];
    private List<CommandEntry> commands = [];
    private List<CustomCommand> custom = [];

    public void Open()
    {
        open = true;
        query = "";
        cached = (-1, "");
    }

    public void Draw(Vector2 corner)
    {
        if (open)
        {
            ImGui.OpenPopup("picker");
            open = false;
            focusSearch = true;
        }
        if (!ImGui.IsPopupOpen("picker"))
            return;

        // Some fonts are wider than others: the window grows to fit its tabs, and the tabs fill the window.
        var (edge, gap, inside) = (UI.Draw.Px(8), UI.Draw.Px(4), UI.Draw.Px(8));
        var tabs = Tabs.Select(n => MathF.Ceiling(ImGui.CalcTextSize(n).X) + (inside * 2)).ToList();
        var needed = tabs.Sum() + (gap * (tabs.Count - 1)) + (edge * 2);
        var size = new Vector2(Math.Max(UI.Draw.Px(330), needed), UI.Draw.Px(270));
        var spare = MathF.Floor((size.X - needed) / tabs.Count);
        var view = Screens.Of(corner - size, size);
        ImGui.SetNextWindowPos(Vector2.Max(corner, view.Pos + size), ImGuiCond.Appearing, new Vector2(1, 1));
        ImGui.SetNextWindowSize(size);
        using var style = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(edge))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6)))
            .Push(ImGuiStyleVar.FramePadding, new Vector2(inside, UI.Draw.Px(3)));
        using var popup = ImRaii.Popup("picker");
        if (!popup)
            return;

        for (var i = 0; i < Tabs.Length; i++)
        {
            if (i > 0)
                ImGui.SameLine(0, gap);
            using var c = ImRaii
                .PushColor(ImGuiCol.Button, plugin.Theme.Accent, i == tab)
                .Push(ImGuiCol.ButtonHovered, plugin.Theme.Accent, i == tab)
                .Push(ImGuiCol.Text, plugin.Theme.On, i == tab);
            if (ImGui.Button(Tabs[i], new Vector2(tabs[i] + spare, 0)))
            {
                tab = i;
                focusSearch = true;
            }
        }

        if (focusSearch)
        {
            ImGui.SetKeyboardFocusHere();
            focusSearch = false;
        }
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##find", "Search", ref query, 60);
        Refresh();

        using var child = ImRaii.Child("items", Vector2.Zero, false, ImGuiWindowFlags.NoBackground);
        if (!child)
            return;
        switch (tab)
        {
            case 0:
                DrawEmoji();
                break;
            case 1:
                DrawEmotes();
                break;
            case 2:
                DrawPhrases();
                break;
            case 3:
                DrawMacros();
                break;
            case 5:
                Symbols.Draw(plugin, query, s => input.Insert(s, false));
                break;
            default:
                DrawCommands();
                break;
        }
    }

    private void Refresh()
    {
        if (cached == (tab, query))
            return;
        cached = (tab, query);
        var q = query.Trim();
        bool Has(string s) => q.Length == 0 || s.Contains(q, StringComparison.OrdinalIgnoreCase);
        switch (tab)
        {
            case 0:
                emoji = q.Length == 0 ? [.. FrontEmoji(), .. Emoji.All] : Emoji.Search(q).ToList();
                break;
            case 1:
                plays = GameActions.Bypass;
                locked.Clear();
                locked.UnionWith(plugin.Actions.Emotes().Where(e => !GameActions.Unlocked(e)).Select(e => e.Id));
                emotes = plugin
                    .Actions.Emotes()
                    .Where(e => (Has(e.Name) || Has(e.Command)) && (plays is not null || !locked.Contains(e.Id)))
                    .ToList();
                heads.Clear();
                if (q.Length == 0)
                    FrontEmotes();
                break;
            case 2:
                phrases = plugin.Phrases.Search(q).DistinctBy(p => (p.Text, p.GroupId)).Take(q.Length == 0 ? int.MaxValue : 300).ToList();
                break;
            case 3:
                macros = plugin.Actions.Macros(false).Concat(plugin.Actions.Macros(true)).Where(m => Has(m.Name)).ToList();
                custom = plugin.Commands.Actions.Where(c => Has(c.Name)).ToList();
                break;
            default:
                commands = GameActions
                    .PluginCommands()
                    .Where(c => Has(c.Name) || Has(c.Detail) || Has(c.From?.Name ?? ""))
                    .OrderBy(c => c.From?.Name ?? "~", StringComparer.OrdinalIgnoreCase)
                    .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                heads.Clear();
                if (q.Length == 0)
                    FrontCommands();
                break;
        }
    }

    private IEnumerable<EmojiEntry> FrontEmoji()
    {
        var c = plugin.Config;
        foreach (var n in c.EmojiKept)
            if (Emoji.TryGet(n, out var e))
                yield return e with
                {
                    Category = Kept,
                };
        foreach (var n in Habits.Top(c.EmojiUse, DateTime.Now).Except(c.EmojiKept).Take(20))
            if (Emoji.TryGet(n, out var e))
                yield return e with
                {
                    Category = Often,
                };
    }

    private void FrontEmotes()
    {
        var c = plugin.Config;
        List<EmoteInfo> Pick(IEnumerable<string> commands) =>
            commands.Select(x => emotes.Find(e => e.Command == x)).OfType<EmoteInfo>().ToList();
        var kept = Pick(c.EmoteKept);
        var often = Pick(Habits.Top(c.EmoteUse, DateTime.Now).Except(c.EmoteKept)).Take(6).ToList();
        if (kept.Count + often.Count == 0)
            return;
        if (kept.Count > 0)
            heads[0] = Kept;
        if (often.Count > 0)
            heads[kept.Count] = Often;
        heads[kept.Count + often.Count] = "All emotes";
        emotes = [.. kept, .. often, .. emotes];
    }

    private void FrontCommands()
    {
        var kept = plugin.Config.CommandKept.Select(x => commands.Find(c => c.Name == x)).OfType<CommandEntry>().ToList();
        if (kept.Count == 0)
            return;
        heads[0] = Kept;
        heads[kept.Count] = "All commands";
        commands = [.. kept, .. commands];
    }

    private void Keep(List<string> kept, string what)
    {
        if (!ImGui.IsItemClicked(ImGuiMouseButton.Right))
            return;
        if (!kept.Remove(what))
            kept.Add(what);
        plugin.SaveQuietly();
        cached = (-1, "");
    }

    private static string KeepTip(List<string> kept, string what) =>
        kept.Contains(what) ? "Right-click to unfavourite" : "Right-click to favourite";

    private void DrawEmoji()
    {
        var cell = UI.Draw.Px(30);
        var pic = UI.Draw.Px(22);
        var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / cell));
        var top = ImGui.GetScrollY() - cell;
        var bottom = top + ImGui.GetWindowHeight() + (cell * 2);
        var y = 0f;
        var col = 0;
        var group = "";
        for (var i = 0; i < emoji.Count; i++)
        {
            var e = emoji[i];
            if (query.Length == 0 && e.Category != group)
            {
                if (col > 0)
                {
                    y += cell;
                    col = 0;
                }
                group = e.Category;
                if (y >= top && y <= bottom)
                {
                    ImGui.SetCursorPos(new Vector2(0, y + UI.Draw.Px(4)));
                    ImGui.TextDisabled(group);
                }
                y += ImGui.GetTextLineHeight() + UI.Draw.Px(8);
            }

            if (y >= top && y <= bottom)
            {
                ImGui.SetCursorPos(new Vector2(col * cell, y));
                var at = ImGui.GetCursorScreenPos();
                ImGui.PushID(i);
                if (ImGui.InvisibleButton("e", new Vector2(cell)))
                    input.Insert($":{e.Name}: ");
                ImGui.PopID();
                Keep(plugin.Config.EmojiKept, e.Name);
                if (ImGui.IsItemHovered())
                {
                    ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(cell), plugin.Theme.Raise, UI.Draw.Px(6));
                    UI.Draw.Tip($":{e.Name}:\n{KeepTip(plugin.Config.EmojiKept, e.Name)}");
                }

                var o = at + new Vector2((cell - pic) / 2);
                if (plugin.EmojiArt.Get(e.File, pic) is { } tex)
                    ImGui.GetWindowDrawList().AddImage(tex.Handle, o, o + new Vector2(pic));
            }

            if (++col == columns)
            {
                col = 0;
                y += cell;
            }
        }

        if (emoji.Count == 0)
            ImGui.TextDisabled("No emoji match");
        ImGui.SetCursorPos(new Vector2(0, y + cell));
        ImGui.Dummy(Vector2.Zero);
    }

    private void Head(int i)
    {
        if (!heads.TryGetValue(i, out var head))
            return;
        ImGui.Dummy(new Vector2(0, UI.Draw.Px(i > 0 ? 6 : 1)));
        ImGui.TextDisabled(head);
        ImGui.Dummy(new Vector2(0, UI.Draw.Px(2)));
    }

    private bool Row(int i, uint icon, string name, string detail, PluginIcon? from = null, PluginIcon? by = null) =>
        Row(plugin, i, icon, name, detail, from, icon > 0 || from is not null ? 28 : 23, by);

    public static bool Row(
        Plugin plugin,
        int i,
        uint icon,
        string name,
        string detail,
        PluginIcon? from,
        float height,
        PluginIcon? by = null
    )
    {
        var h = UI.Draw.Px(height);
        var w = ImGui.GetContentRegionAvail().X;
        var at = ImGui.GetCursorScreenPos();
        ImGui.PushID(i);
        var hit = ImGui.InvisibleButton("r", new Vector2(w, h));
        ImGui.PopID();
        if (!ImGui.IsItemVisible())
            return hit;
        var dl = ImGui.GetWindowDrawList();
        if (ImGui.IsItemHovered())
            dl.AddRectFilled(at, at + new Vector2(w, h), plugin.Theme.Raise, UI.Draw.Px(6));
        var x = at.X + UI.Draw.Px(6);
        if (icon > 0)
        {
            var s = UI.Draw.Px(23);
            var o = new Vector2(x, at.Y + ((h - s) / 2));
            if (Svc.Textures.GetFromGameIcon(new GameIconLookup(icon)).GetWrapOrDefault() is { } tex)
                dl.AddImageRounded(tex.Handle, o, o + new Vector2(s), Vector2.Zero, Vector2.One, 0xFFFFFFFF, UI.Draw.Px(4));
            x += s + UI.Draw.Px(8);
        }

        if (from is not null)
        {
            var s = UI.Draw.Px(20);
            PluginFace.Draw(plugin, from, new Vector2(x, MathF.Round(at.Y + ((h - s) / 2))), s);
            x += s + UI.Draw.Px(8);
        }

        var y = at.Y + ((h - ImGui.GetTextLineHeight()) / 2);
        detail = UI.Draw.Fit(detail, w * 0.5f, true);
        var dw = detail.Length > 0 ? UI.Draw.Size(detail, true).X + UI.Draw.Px(12) : 0;
        var mark = by is null ? 0 : UI.Draw.Px(15);
        name = UI.Draw.Fit(name, at.X + w - dw - x - (mark > 0 ? mark + UI.Draw.Px(6) : 0));
        UI.Draw.Text(new Vector2(x, y), plugin.Theme.Ink, name);
        if (by is not null)
            PluginFace.Draw(
                plugin,
                by,
                new Vector2(MathF.Round(x + UI.Draw.Size(name).X + UI.Draw.Px(6)), MathF.Round(at.Y + ((h - mark) / 2))),
                mark
            );
        if (detail.Length > 0)
            UI.Draw.Text(new Vector2(at.X + w - dw + UI.Draw.Px(6), y + UI.Draw.Px(1)), plugin.Theme.Dim, detail, true);
        return hit;
    }

    private void DrawEmotes()
    {
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        for (var i = 0; i < emotes.Count; i++)
        {
            Head(i);
            var by = locked.Contains(emotes[i].Id) ? plays : null;
            var hit = Row(i, emotes[i].Icon, emotes[i].Name, emotes[i].Command, by: by);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip((by is null ? "" : $"With {by.Name}\n") + KeepTip(plugin.Config.EmoteKept, emotes[i].Command));
            Keep(plugin.Config.EmoteKept, emotes[i].Command);
            if (!hit)
                continue;
            if (plugin.Outbox.Send(emotes[i].Command, input.Target) is { } problem)
                input.Fail(problem);
            ImGui.CloseCurrentPopup();
        }

        if (emotes.Count == 0)
            ImGui.TextDisabled("No emotes match");
    }

    private void DrawPhrases()
    {
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        var clip = new ImGuiListClipper();
        clip.Begin(phrases.Count, UI.Draw.Px(23));
        while (clip.Step())
        {
            for (var i = clip.DisplayStart; i < clip.DisplayEnd; i++)
            {
                if (!Row(i, 0, phrases[i].Text, phrases[i].Group))
                    continue;
                input.Insert(phrases[i].Token + " ");
                ImGui.CloseCurrentPopup();
                input.Focus();
            }
        }

        clip.End();
        if (phrases.Count == 0)
            ImGui.TextDisabled("No phrases match");
    }

    private void DrawMacros()
    {
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        heads.Clear();
        (heads[0], heads[-1]) = ("Your actions", "Game macros");
        Head(0);
        for (var i = 0; i < custom.Count; i++)
        {
            var hit = Row(1000 + i, 0, "/" + custom[i].Name, custom[i].IsShortcut ? custom[i].Lines()[0] : "");
            var hover = ImGui.IsItemHovered();
            if (hover)
                UI.Draw.Tip("Right-click to edit it");
            // On letting go: before that, the chat underneath would still get the rest of the click.
            if (hover && ImGui.IsMouseReleased(ImGuiMouseButton.Right))
            {
                plugin.ActionEditor.Open(custom[i]);
                ImGui.CloseCurrentPopup();
            }

            if (!hit)
                continue;
            if (plugin.Commands.Run(custom[i], input.Target) is { } problem)
                input.Fail(problem);
            ImGui.CloseCurrentPopup();
        }

        if (Row(999, 0, "New action…", ""))
        {
            plugin.ActionEditor.New();
            ImGui.CloseCurrentPopup();
        }

        ImGui.Dummy(new Vector2(0, UI.Draw.Px(5)));
        Head(-1);
        for (var i = 0; i < macros.Count; i++)
        {
            if (!Row(i, macros[i].Icon, macros[i].Name, macros[i].Shared ? "Shared" : ""))
                continue;
            plugin.Actions.RunMacro(macros[i]);
            ImGui.CloseCurrentPopup();
        }

        if (macros.Count == 0)
            ImGui.TextDisabled(query.Length > 0 ? "No macros match" : "You have no macros yet");
    }

    private void DrawCommands()
    {
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        for (var i = 0; i < commands.Count; i++)
        {
            Head(i);
            var c = commands[i];
            var hit = Row(i, 0, c.Name, c.From?.Name ?? "", c.From);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip($"{c.Detail}\n{KeepTip(plugin.Config.CommandKept, c.Name)}".Trim());
            Keep(plugin.Config.CommandKept, c.Name);
            if (!hit)
                continue;
            // Many need something typed after them, so it waits for Enter. Ctrl+Z brings back what was there.
            input.Note();
            input.SetText(c.Name + " ", c.Name.Length + 1);
            input.Note();
            ImGui.CloseCurrentPopup();
            input.Focus();
        }

        if (commands.Count == 0)
            ImGui.TextDisabled("No plugin commands match");
    }
}
