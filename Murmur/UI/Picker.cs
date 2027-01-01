using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;
using Murmur.Text;

namespace Murmur.UI;

public sealed class Picker(Plugin plugin, ChatInput input)
{
    public const string Kept = "Favourites";
    private const string Often = "Often used";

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
    private List<Phrase> phrases = [],
        keptPhrases = [];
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
        // Mods can be searched for too, so the list can be another one now.
        if (plugin.ModdedEmotes.Take() is { } modded)
            plugin.Cost.Note($"{modded} modded, {Postures.Now()}");
        if (tab == 1 && plugin.Config.ModdedEmotes && plugin.ModdedEmotes.See(Postures.Now()))
            cached = (-1, "");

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
                using (plugin.Cost.Slow("modded emotes"))
                    plugin.ModdedEmotes.Look(plugin.Config.ModdedEmotes);
                plays = GameActions.Bypass;
                locked.Clear();
                locked.UnionWith(plugin.Actions.Emotes().Where(e => !GameActions.Unlocked(e)).Select(e => e.Id));
                emotes = plugin
                    .Actions.Emotes()
                    .Where(e =>
                        (Has(e.Name) || Has(e.Command) || plugin.ModdedEmotes.Of(e.Id)?.Changes.Any(m => Has(m.Mod.Name)) == true)
                        && (plays is not null || !locked.Contains(e.Id))
                    )
                    .ToList();
                heads.Clear();
                if (q.Length == 0)
                    FrontEmotes();
                break;
            case 2:
                phrases = plugin.Phrases.Search(q).DistinctBy(p => (p.Text, p.GroupId)).Take(q.Length == 0 ? int.MaxValue : 300).ToList();
                keptPhrases =
                    q.Length > 0 ? [] : plugin.Config.PhraseKept.Select(k => phrases.Find(p => p.Text == k)).OfType<Phrase>().ToList();
                break;
            case 3:
                macros = plugin.Actions.Macros(false).Concat(plugin.Actions.Macros(true)).Where(m => Has(m.Name)).ToList();
                custom = plugin.Commands.Actions.Where(c => Has(c.Name) || Has(c.Label) || Has(c.About)).ToList();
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
        Flip(kept, what);
        plugin.SaveQuietly();
        cached = (-1, "");
    }

    public static void Flip(List<string> kept, string what)
    {
        if (!kept.Remove(what))
            kept.Add(what);
    }

    public static void Star(Plugin plugin, Vector2 middle) =>
        UI.Draw.Icon(FontAwesomeIcon.Star, middle, plugin.Theme.Accent, UI.Draw.Px(8));

    public static string KeepTip(List<string> kept, string what) =>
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
                if (plugin.Config.EmojiKept.Contains(e.Name))
                    Star(plugin, at + new Vector2(cell - UI.Draw.Px(5), UI.Draw.Px(6)));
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

    private bool Row(
        int i,
        uint icon,
        string name,
        string detail,
        PluginIcon? from = null,
        PluginIcon? by = null,
        bool star = false,
        bool? modded = null
    ) => Row(plugin, i, icon, name, detail, from, icon > 0 || from is not null ? 28 : 23, by, star, modded);

    public static bool Row(
        Plugin plugin,
        int i,
        uint icon,
        string name,
        string detail,
        PluginIcon? from,
        float height,
        PluginIcon? by = null,
        bool star = false,
        bool? modded = null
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
        var after = (mark > 0 ? mark + UI.Draw.Px(6) : 0) + (modded is null ? 0 : UI.Draw.Px(18));
        name = UI.Draw.Fit(name, at.X + w - dw - x - after - (star ? UI.Draw.Px(16) : 0));
        UI.Draw.Text(new Vector2(x, y), plugin.Theme.Ink, name);
        if (by is not null)
            PluginFace.Draw(
                plugin,
                by,
                new Vector2(MathF.Round(x + UI.Draw.Size(name).X + UI.Draw.Px(6)), MathF.Round(at.Y + ((h - mark) / 2))),
                mark
            );
        var end = x + UI.Draw.Size(name).X + after;
        var middle = MathF.Round(y) + UI.Draw.Halfway("H");
        if (modded is { } now)
            Modded(plugin, new Vector2(end - UI.Draw.Px(6), middle), now);
        if (star)
            Star(plugin, new Vector2(end + UI.Draw.Px(12), middle));

        if (detail.Length > 0)
            UI.Draw.Text(new Vector2(at.X + w - dw + UI.Draw.Px(6), y + UI.Draw.Px(1)), plugin.Theme.Dim, detail, true);
        return hit;
    }

    public static void Modded(Plugin plugin, Vector2 at, bool now) =>
        UI.Draw.Icon(FontAwesomeIcon.PuzzlePiece, at, now ? plugin.Theme.Accent : plugin.Theme.Dim, UI.Draw.Px(10));

    private void DrawEmotes()
    {
        var shows = !plugin.Standing.Now.Silent;
        if (ImGui.Checkbox("Show in chat", ref shows) && plugin.Standing.SilentEmotes(plugin, !shows) is { } no)
            input.Fail(no);
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        for (var i = 0; i < emotes.Count; i++)
        {
            Head(i);
            var by = locked.Contains(emotes[i].Id) ? plays : null;
            var star = plugin.Config.EmoteKept.Contains(emotes[i].Command);
            var changes = plugin.ModdedEmotes.Of(emotes[i].Id);
            var mods = changes is null ? [] : ModdedEmotes.Mods(changes.Changes).Where(m => m.Folder.Length > 0).ToList();
            var hit = Row(i, emotes[i].Icon, emotes[i].Name, emotes[i].Command, by: by, star: star, modded: changes?.Applies);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip(by is null ? "" : $"With {by.Name}", () =>
                {
                    if (changes is not null)
                        Tell(plugin, changes);
                    ImGui.TextUnformatted(mods.Count > 0 ? OptionsTip : KeepTip(plugin.Config.EmoteKept, emotes[i].Command));
                });
            if (mods.Count > 0)
                ModMenu(i, mods, emotes[i].Command);
            else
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

    // What it would do right now stands out.
    public static void Tell(Plugin plugin, ModdedEmotes.Seen changes)
    {
        foreach (var line in ModdedEmotes.Tell(changes))
        {
            using var together = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0, ImGui.GetStyle().ItemSpacing.Y));
            for (var n = 0; n < line.Count; n++)
            {
                if (n > 0)
                    ImGui.SameLine();
                UI.Draw.Words(line[n].Text, line[n].Lit ? plugin.Theme.Accent : null);
            }
        }
    }

    private const string OptionsTip = "Right-click for options";

    // One jump for each mod, the most important one first.
    private void ModMenu(int i, List<ModdedEmotes.Mod> mods, string command)
    {
        ModdedEmotes.Mod? show = null;
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5))))
        using (var menu = ImRaii.ContextPopupItem("emote" + i))
            if (menu)
            {
                if (ImGui.Selectable(plugin.Config.EmoteKept.Contains(command) ? "Unfavourite" : "Favourite"))
                {
                    Flip(plugin.Config.EmoteKept, command);
                    plugin.SaveQuietly();
                    cached = (-1, "");
                }

                if (mods.Count > 1)
                    ImGui.TextDisabled("Open in Penumbra");
                foreach (var mod in mods)
                    if (ImGui.Selectable(mods.Count == 1 ? "Open in Penumbra" : $"{mod.Name.Replace("##", "# #")}##{mod.Folder}"))
                        show = mod;
            }

        if (show is null)
            return;
        if (Penumbra.Show(show))
            ImGui.CloseCurrentPopup();
        else
            input.Fail("Penumbra couldn't open that mod");
    }

    private void DrawPhrases()
    {
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        heads.Clear();
        if (keptPhrases.Count > 0)
        {
            (heads[0], heads[keptPhrases.Count]) = (Kept, "All phrases");
            Head(0);
            for (var i = 0; i < keptPhrases.Count; i++)
                PhraseRow(KeptFrom + i, keptPhrases[i]);
            Head(keptPhrases.Count);
        }

        var clip = new ImGuiListClipper();
        clip.Begin(phrases.Count, UI.Draw.Px(23));
        while (clip.Step())
        {
            for (var i = clip.DisplayStart; i < clip.DisplayEnd; i++)
                PhraseRow(i, phrases[i]);
        }

        clip.End();
        if (phrases.Count == 0)
            ImGui.TextDisabled("No phrases match");
    }

    // Both lists can have the same one.
    private const int KeptFrom = 1_000_000;

    private void PhraseRow(int i, Phrase p)
    {
        var kept = plugin.Config.PhraseKept;
        var hit = Row(i, 0, p.Text, p.Group, star: kept.Contains(p.Text));
        if (ImGui.IsItemHovered())
            UI.Draw.Tip(KeepTip(kept, p.Text));
        Keep(kept, p.Text);
        if (!hit)
            return;
        input.Insert(p.Token + " ");
        ImGui.CloseCurrentPopup();
        input.Focus();
    }

    private void DrawMacros()
    {
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        heads.Clear();
        (heads[0], heads[1], heads[2]) = (Kept, "Your actions", "Game macros");
        if (query.Trim().Length == 0)
        {
            var actions = custom.FindAll(c => plugin.Config.ActionKept.Contains(c.Name));
            var games = macros.FindAll(m => plugin.Config.MacroKept.Contains(m.Key));
            if (actions.Count + games.Count > 0)
                Head(0);
            for (var i = 0; i < actions.Count; i++)
                ActionRow(KeptFrom + 1000 + i, actions[i]);
            for (var i = 0; i < games.Count; i++)
                MacroRow(KeptFrom + i, games[i]);
        }

        Head(1);
        for (var i = 0; i < custom.Count; i++)
            ActionRow(1000 + i, custom[i]);
        if (Row(999, 0, "New action…", ""))
        {
            plugin.ActionEditor.New();
            ImGui.CloseCurrentPopup();
        }

        Head(2);
        for (var i = 0; i < macros.Count; i++)
            MacroRow(i, macros[i]);
        if (macros.Count == 0)
            ImGui.TextDisabled(query.Length > 0 ? "No macros match" : "You have no macros yet");
    }

    private void ActionRow(int i, CustomCommand c)
    {
        var kept = plugin.Config.ActionKept;
        var about =
            c.About.Trim().Length > 0 ? c.About
            : c.Label.Trim().Length > 0 ? "/" + c.Name
            : c.IsShortcut ? c.Lines()[0]
            : "";
        var hit = Row(i, 0, c.Title, about, star: kept.Contains(c.Name));
        if (ImGui.IsItemHovered())
            UI.Draw.Tip(OptionsTip);
        var edit = false;
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5))))
        using (var menu = ImRaii.ContextPopupItem("action" + i))
            if (menu)
            {
                if (ImGui.Selectable(kept.Contains(c.Name) ? "Unfavourite" : "Favourite"))
                {
                    Flip(kept, c.Name);
                    plugin.SaveQuietly();
                }

                edit = ImGui.Selectable("Edit…");
            }

        if (edit)
            plugin.ActionEditor.Open(c);
        else if (!hit)
            return;
        else if (plugin.Commands.Run(c, input.Target) is { } problem)
            input.Fail(problem);
        ImGui.CloseCurrentPopup();
    }

    private void MacroRow(int i, MacroInfo m)
    {
        var kept = plugin.Config.MacroKept;
        var hit = Row(i, m.Icon, m.Name, m.Shared ? "Shared" : "", star: kept.Contains(m.Key));
        if (ImGui.IsItemHovered())
            UI.Draw.Tip(KeepTip(kept, m.Key));
        Keep(kept, m.Key);
        if (!hit)
            return;
        plugin.Actions.RunMacro(m);
        ImGui.CloseCurrentPopup();
    }

    private void DrawCommands()
    {
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        for (var i = 0; i < commands.Count; i++)
        {
            Head(i);
            var c = commands[i];
            var hit = Row(i, 0, c.Name, c.From?.Name ?? "", c.From, star: plugin.Config.CommandKept.Contains(c.Name));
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
