using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void ThemePart(Configuration c)
    {
        Themes(c);
        if (c.Theme == Theme.OwnName)
            MyTheme(c);
        Label("Layout");
        if (Choice("Blocks", c.Layout == Layout.Blocks))
        {
            c.Layout = Layout.Blocks;
            plugin.Save();
        }
        ImGui.SameLine();
        if (Choice("Rows", c.Layout == Layout.Rows))
        {
            c.Layout = Layout.Rows;
            plugin.Save();
        }
        if (c.Layout == Layout.Blocks)
            Check("Line up text", ref c.LineUp, "After the name.");

        Label("Font");
        if (Choice("Dalamud", !c.SmoothFont))
            Font(false);
        ImGui.SameLine();
        if (Choice("Noto Sans", c.SmoothFont && !c.ComicSans))
            Font(true);
        if (Fonts.ComicSans is not null)
        {
            ImGui.SameLine();
            if (Choice("Comic Sans", c.SmoothFont && c.ComicSans))
                Font(true, true);
        }

        Label("Text size");
        if (Fonts.Fixed(c))
        {
            // The game's font only exists in these sizes; anything between them would be stretched and blurry.
            var now = Fonts.GameSizes.MinBy(s => Math.Abs(s - c.FontSizePt));
            foreach (var pt in Fonts.GameSizes.SkipLast(1))
            {
                if (Choice(pt.ToString("0.#"), pt == now))
                {
                    c.FontSizePt = pt;
                    plugin.RebuildFont();
                    plugin.Save();
                }
                ImGui.SameLine();
            }

            ImGui.NewLine();
        }
        else
        {
            var pt = (int)MathF.Round(c.FontSizePt);
            ImGui.SetNextItemWidth(UI.Draw.Px(180));
            if (ImGui.SliderInt("##size", ref pt, 9, 24, "%d pt"))
                c.FontSizePt = pt;
            // Only when the slider is let go: every change rebuilds the font.
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                plugin.RebuildFont();
                plugin.Save();
            }
        }

        void Font(bool smooth, bool comic = false)
        {
            (c.SmoothFont, c.ComicSans) = (smooth, comic);
            plugin.RebuildFont();
            plugin.Save();
        }
    }

    private void WindowPart(Configuration c)
    {
        Percent("Opacity", ref c.Opacity);
        if (c.Layout == Layout.Blocks)
            Percent("Block opacity", ref c.BlockOpacity);
        Check("Fade when idle", ref c.FadeWhenIdle, "Only the background.");
        var locked = c.Locked && c.Docks.TrueForAll(d => d.Locked);
        Check("Lock all windows", ref locked, "", () => c.LockAll(locked));
        Check("Hold Ctrl to unlock", ref c.CtrlUnlocks, "To move, resize or dock locked windows.");
        var through = c.ClickThrough && c.Docks.TrueForAll(d => d.ClickThrough);
        Check("Click through all windows", ref through, "Turn it off with the button on top.", () => c.ClickThroughAll(through));
        Check("Small animations", ref c.Animate);
        Check("Menu and button sounds", ref c.MenuSounds);
        if (Button("Reset window positions"))
            plugin.ResetPlaces();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Or use /murmur reset.");

        Section("Buttons along the top");
        ToolPart(c);

        Section("Server info bar");
        BarPart(c);
    }

    private void HidePart(Configuration c)
    {
        Check("Hide game chat", ref c.HideNative);
        NeedsChat2Off();
        if (c is { HideNative: true, TakeKeys: false })
            ImGui.TextDisabled("Enter still opens the game's chat. Change that under Writing.");
        ImGui.TextUnformatted("Hide Murmur");
        using (ImRaii.PushIndent())
            Hiding(c);

        Section("Duties");
        DutyPart(c);
    }

    private void Hiding(Configuration c)
    {
        Check("In cutscenes", ref c.HideInCutscenes, "Enter still opens it where there's chat.");
        if (c.HideInCutscenes)
            using (ImRaii.PushIndent())
                Check("Except where there's chat", ref c.StayWithGameChat, "As in some duties.");
        var pose = !c.ShowInGpose;
        Check("In group pose", ref pose, "Enter still opens it.", () => c.ShowInGpose = !pose);
        Check("In fights", ref c.HideInFights, "Enter still opens it.");
        Check("With the game's interface", ref c.HideWithGame, "", () => Svc.Interface.UiBuilder.DisableUserUiHide = !c.HideWithGame);
        Opening(c);
    }

    private static readonly (int Seconds, string Name)[] Stays =
    [
        (2, "2 seconds"),
        (10, "10 seconds"),
        (30, "30 seconds"),
        (0, "Until it's over"),
    ];

    private void Opening(Configuration c)
    {
        Label("Opens for");
        ImGui.SetNextItemWidth(UI.Draw.Px(220));
        var chosen = c.OpensFor.Count == 0 ? "Only Enter" : string.Join(", ", Sources.All.Where(c.OpensFor.Contains).Select(Names.Source));
        using (var combo = ImRaii.Combo("##opens", UI.Draw.Fit(chosen, UI.Draw.Px(180)), ImGuiComboFlags.HeightLargest))
            if (combo)
                foreach (var s in Sources.All.Where(CanOpen))
                {
                    var on = c.OpensFor.Contains(s);
                    using var ink = ImRaii.PushColor(ImGuiCol.Text, plugin.Theme.Colour(Sources.Conv(s)));
                    if (!ImGui.Checkbox($"{Names.Source(s)}##{s}", ref on))
                        continue;
                    c.OpensFor = Kind.Switch(c.OpensFor, s, on);
                    plugin.Save();
                }
            else if (ImGui.IsItemHovered())
                UI.Draw.Tip("New messages there bring it back.");

        Label("Stays open");
        ImGui.SetNextItemWidth(UI.Draw.Px(220));
        var now = Array.Find(Stays, s => s.Seconds == c.StaysOpen).Name ?? $"{c.StaysOpen} seconds";
        using (var combo = ImRaii.Combo("##stays", now))
            if (combo)
                foreach (var (seconds, name) in Stays)
                    if (ImGui.Selectable(name, c.StaysOpen == seconds))
                    {
                        c.StaysOpen = seconds;
                        plugin.Save();
                    }

        bool CanOpen(string s) =>
            s is not (Convs.Alerts or Convs.Log or Convs.Battle)
            && (!Convs.IsLinkshell(s) || plugin.Linkshells.Contains(s) || c.OpensFor.Contains(s));
    }

    private void Themes(Configuration c)
    {
        Label("Theme");
        foreach (var t in Theme.All)
        {
            if (Choice(t.Name, c.Theme == t.Name))
            {
                c.Theme = t.Name;
                plugin.Save();
            }
            ImGui.SameLine();
        }

        if (Choice("Custom", c.Theme == Theme.OwnName))
            StartOwn(c);
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Your own colours.");
        ImGui.SameLine();

        ImGui.NewLine();
        ShareTheme(c);
    }

    private Configuration? unpasted;
    private string shared = "";

    private void ShareTheme(Configuration c)
    {
        Label("Share theme");
        if (Button("Copy"))
        {
            UI.Draw.Copy(ThemeText.Write(c));
            shared = "Copied";
        }

        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Theme and channel colours, as text.");
        ImGui.SameLine();
        if (Button("Paste"))
        {
            var theme = ThemeText.Read(UI.Draw.Paste());
            shared = theme is null ? "No theme to paste" : "";
            if (theme is not null)
            {
                unpasted = new Configuration
                {
                    Theme = c.Theme,
                    MyTheme = c.MyTheme,
                    Colours = new Dictionary<string, uint>(c.Colours),
                };
                theme.Use(c);
                Recolour();
            }
        }

        if (unpasted is { } was)
        {
            ImGui.SameLine();
            if (ImGui.Button("Undo"))
            {
                (c.Theme, c.MyTheme) = (was.Theme, was.MyTheme);
                c.Colours.Clear();
                foreach (var (key, colour) in was.Colours)
                    c.Colours[key] = colour;
                (unpasted, shared) = (null, "");
                Recolour();
            }
        }

        if (shared.Length > 0)
        {
            ImGui.SameLine();
            ImGui.TextDisabled(shared);
        }

        void Recolour()
        {
            plugin.Restyle();
            plugin.Save();
        }
    }

    private void TextByChannel(Configuration c) =>
        Check("Colour text by channel", ref c.Layout == Layout.Rows ? ref c.RowColours : ref c.BlockColours);

    private void Percent(string label, ref float part)
    {
        Label(label);
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        var solid = part * 100;
        if (ImGui.SliderFloat("##" + label, ref solid, 0, 100, "%.0f%%"))
            part = solid / 100;
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
    }

    private void ToolPart(Configuration c)
    {
        if (!ImGui.BeginTable("tools", 3))
            return;
        foreach (var (id, name, _) in ToolRow.Buttons)
        {
            ImGui.TableNextColumn();
            var on = !c.HiddenTools.Contains(id);
            Check(name, ref on, "", () =>
            {
                c.HiddenTools.Remove(id);
                if (!on)
                    c.HiddenTools.Add(id);
            });
        }

        ImGui.EndTable();
        if (ImGui.Button("Your own buttons…"))
            plugin.ActionEditor.OpenButtons();
    }

    private void DutyPart(Configuration c)
    {
        Check("Smaller chat in duties", ref c.DutyMode, "With its own size and place.");
        if (!c.DutyMode)
            return;
        Label("Open on");
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        using var combo = ImRaii.Combo("##duty", Names.Of(c.DutyView));
        if (!combo)
            return;
        foreach (var conv in new[] { Convs.Party, Convs.Home }.Concat(c.Tabs.Select(t => t.Id)))
            if (ImGui.Selectable(Names.Of(conv) + "##" + conv, c.DutyView == conv))
            {
                c.DutyView = conv;
                if (c.InDutyLayout)
                    plugin.Window.Open(conv);
                plugin.Save();
            }
    }

    private void BarPart(Configuration c)
    {
        Check("Show below the text box", ref c.BarInChat);
        if (!c.BarInChat)
            return;
        using var indent = ImRaii.PushIndent();
        Check("Time", ref c.BarTime, "Click to change clocks.");
        LongList("bar", () =>
        {
            foreach (var entry in ServerBar.Entries.OrderBy(e => e.Title))
            {
                var on = plugin.ServerBar.Has(entry);
                Check(entry.Title, ref on, "", () => c.BarEntries[entry.Title] = on);
            }
        });
    }

    private void Strength(string label, ref int value)
    {
        var before = value;
        Slider(label, ref value, 0, 100, "%d%%");
        if (value != before)
            plugin.Restyle();
    }

    private void ColouredNames(Configuration c)
    {
        Check("Coloured names", ref c.NameColours);
        if (Looks.Edit(c.EveryName, plugin.Theme, 0, out var done))
            plugin.Restyle();
        if (done)
            plugin.Save();
        if (c.NameColours)
        {
            Strength("Name colours", ref c.NameStrength);
            Check("Colour names by job", ref c.JobColours, "When the job is known. Colours you've picked stay.");
            Check("Colour names by hair (experimental)", ref c.HairColours, "For people who've been near you. Comes before job colours.");
            if (c.HairColours)
            {
                using var indent = ImRaii.PushIndent();
                Strength("Contrast", ref c.HairContrast);
                if (ImGui.IsItemHovered())
                    UI.Draw.Tip("For hair that's hard to read");
            }
        }
    }

    private static readonly (JobRole, string)[] Roles =
    [
        (JobRole.Tank, "Tanks"),
        (JobRole.Healer, "Healers"),
        (JobRole.Damage, "DPS"),
        (JobRole.Crafter, "Crafters"),
        (JobRole.Gatherer, "Gatherers"),
    ];

    private void PluginColours(Configuration c) => Strength("Plugin colours", ref c.AlertStrength);

    private void ColourPart(Configuration c)
    {
        Section("Names and alerts");
        ColouredNames(c);
        if (c is { NameColours: true, JobColours: true } && ImGui.BeginTable("jobs", 3))
        {
            foreach (var (role, name) in Roles)
                Picked(name, Theme.Key(role), plugin.Theme.RoleColour(role));
            ImGui.EndTable();
        }

        PluginColours(c);

        Section("Roleplay");
        Check("Colour roleplay text", ref c.RpStyles);
        if (c.RpStyles && ImGui.BeginTable("rp", 3))
        {
            Picked("\"Speech\"", "rp:speech", plugin.Theme.Speech);
            Picked("*Actions*", "rp:action", plugin.Theme.Action);
            Picked("((OOC))", "rp:ooc", plugin.Theme.Ooc);
            ImGui.EndTable();
        }

        Section("Channels");
        TextByChannel(c);
        ChannelColours();

        if (plugin.AllLinkshells.ToList() is { Count: > 0 } shells)
        {
            Section("Your linkshells");
            using var table = ImRaii.Table("shells", 2);
            if (table)
                foreach (var conv in shells)
                    Picked(Names.Of(conv), conv, plugin.Theme.Colour(conv));
        }

        if (c.Colours.Count > 0 && ImGui.Button("Reset to theme colours"))
        {
            c.Colours.Clear();
            plugin.Restyle();
            plugin.Save();
        }
        Section("Players");
        if (c.PeopleColours.Count == 0 && c.PeopleLooks.Count == 0)
            ImGui.TextDisabled("Nobody yet. Click a name in chat, then More, to pick a colour.");
        else
            Check("Use picked colours", ref c.UsePeopleColours, changed: plugin.Restyle);
        var people = PeopleWithColours(c);
        var found = people.Count > 1 ? FindPeople(c, people) : people;
        var top = ImGui.GetCursorPosY();
        LongList("people", () => PeopleColours(found, people));
        // As tall as with all of them, or the page would move while a name is typed.
        var left = top + Math.Min(people.Count * ImGui.GetFrameHeightWithSpacing(), LongestList) - ImGui.GetCursorPosY();
        if (found.Count < people.Count && left > 0)
            ImGui.Dummy(new Vector2(1, left));
    }

    private void MyTheme(Configuration c)
    {
        var m = c.MyTheme;
        if (ImGui.BeginTable("mine", 3))
        {
            Own("Background", ref m.Bg);
            Own("Side bar", ref m.Side);
            Own("Messages", ref m.Raise);
            Own("Text", ref m.Ink);
            Own("Faint text", ref m.Dim);
            Own("Accent", ref m.Accent);
            ImGui.EndTable();
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Reset to");
        foreach (var t in Theme.All)
        {
            ImGui.SameLine();
            if (ImGui.Button(t.Name + "##reset"))
            {
                c.MyTheme = t.Copy();
                plugin.Restyle();
                plugin.Save();
            }
        }
    }

    private void ChannelColours()
    {
        if (ImGui.BeginTable("channels", 3))
        {
            foreach (
                var conv in new[]
                {
                    Convs.Near,
                    Convs.Company,
                    Convs.Party,
                    "ls1",
                    "cw1",
                    Convs.AnyTell,
                    Convs.Novice,
                    Convs.Pvp,
                    Convs.Alerts,
                }
            )
            {
                Picked(
                    conv switch
                    {
                        Convs.Near => "Say",
                        "ls1" => "Linkshells",
                        "cw1" => "Cross-world LS",
                        Convs.AnyTell => "Tells",
                        _ => Names.Of(conv),
                    },
                    Theme.Key(conv),
                    plugin.Theme.Colour(conv)
                );
                if (conv == Convs.Party)
                    Picked("Alliance", "alliance", plugin.Theme.Colour("", Dalamud.Game.Text.XivChatType.Alliance));
            }

            Picked("Yell", "yell", plugin.Theme.Colour("", Dalamud.Game.Text.XivChatType.Yell));
            Picked("Shout", "shout", plugin.Theme.Colour("", Dalamud.Game.Text.XivChatType.Shout));
            Picked("Emotes", "emote", plugin.Theme.Colour("", Dalamud.Game.Text.XivChatType.StandardEmote));
            ImGui.EndTable();
        }
    }

    private string person = "";

    private static List<(string Key, string Name, string Shown, string World)> PeopleWithColours(Configuration c) =>
        c
            .PeopleColours.Keys.Union(c.PeopleLooks.Keys)
            .Select(who => (Key: who, Name: who.Split('@')[0], World: Names.Mask.On ? "" : who.Split('@')[^1]))
            .Select(p => (p.Key, p.Name, Shown: Names.Mask.Name(p.Name), p.World))
            .ToList();

    // The ones that are looked for, in order.
    private List<(string Key, string Name, string Shown, string World)> FindPeople(
        Configuration c,
        List<(string Key, string Name, string Shown, string World)> all
    )
    {
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        ImGui.InputTextWithHint("##person", "Find a player", ref person, 40);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Sort by");
        foreach (var (byWorld, name) in new[] { (false, "Name"), (true, "World") })
        {
            ImGui.SameLine();
            if (!Choice(name, c.PeopleByWorld == byWorld))
                continue;
            c.PeopleByWorld = byWorld;
            plugin.SaveQuietly();
        }

        var words = person.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return all.Where(p => words.All(w => $"{p.Shown} {p.World}".Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(p => c.PeopleByWorld ? p.World : "", StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Shown, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void PeopleColours(
        List<(string Key, string Name, string Shown, string World)> people,
        List<(string Key, string Name, string Shown, string World)> all
    )
    {
        if (people.Count == 0)
        {
            if (all.Count > 0)
                ImGui.TextDisabled("Nobody found");
            return;
        }

        // The worlds below each other, and the buttons too.
        var world = all.Max(p => UI.Draw.Size(p.Shown).X) + UI.Draw.Px(14);
        var wide = Math.Max(world + all.Max(p => UI.Draw.Size(p.World).X) + UI.Draw.Px(8), UI.Draw.Px(210));
        foreach (var p in people)
        {
            using var id = ImRaii.PushId(p.Key);
            var t = plugin.Theme;
            Uses(p.Key);
            var at = ImGui.GetCursorScreenPos() + new Vector2(UI.Draw.Px(2), ImGui.GetStyle().FramePadding.Y);
            NameArt.Text(at, t.NamePaint(p.Name), p.Shown);
            UI.Draw.Text(at + new Vector2(world, 0), t.Dim, p.World);
            ImGui.Dummy(new Vector2(wide, ImGui.GetFrameHeight()));
            ImGui.SameLine();
            using (ImRaii.Disabled(!plugin.Config.UsePeopleColours))
                if (ImGui.Button("Change…"))
                    ImGui.OpenPopup("look");
            ImGui.SameLine();
            if (ImGui.Button("Remove"))
                Looks.Forget(plugin, p.Key);
            using var menu = ImRaii.Popup("look");
            if (!menu)
                continue;
            Looks.Person(plugin, p.Key, p.Name);
            // It gets longer when more is switched on.
            Screens.KeepMenu();
        }
    }

    private void Uses(string person)
    {
        var c = plugin.Config;
        var on = !c.PeopleOff.Contains(person);
        using (ImRaii.Disabled(!c.UsePeopleColours))
            if (ImGui.Checkbox("##on", ref on))
            {
                if (on)
                    c.PeopleOff.Remove(person);
                else
                    c.PeopleOff.Add(person);
                plugin.Restyle();
                plugin.Save();
            }

        ImGui.SameLine();
    }

    private void Own(string label, ref uint colour)
    {
        ImGui.TableNextColumn();
        if (Colours.Edit(label, ref colour, out var done))
            plugin.Restyle();
        if (done)
            plugin.Save();
    }

    private void Picked(string label, string key, uint shown)
    {
        ImGui.TableNextColumn();
        if (Colours.Edit(label + "##" + key, ref shown, out var done))
        {
            plugin.Config.Colours[key] = shown;
            plugin.Restyle();
        }
        if (done)
            plugin.Save();
    }
}
