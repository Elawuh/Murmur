using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void Look(Configuration c)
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
            UI.Draw.Tip("Set the colours on the Colours page.");
        ImGui.SameLine();

        ImGui.NewLine();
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
        Check("Colour text by channel", ref c.Layout == Layout.Rows ? ref c.RowColours : ref c.BlockColours);
        if (c.Layout == Layout.Blocks)
            Check("Line up text after the name", ref c.LineUp, "Longer messages and the ones after it start below the first word.");

        Label("Font");
        if (Choice("Dalamud", !c.SmoothFont))
            Font(false);
        ImGui.SameLine();
        if (Choice("Noto Sans", c.SmoothFont))
            Font(true);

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

        void Font(bool smooth)
        {
            c.SmoothFont = smooth;
            plugin.RebuildFont();
            plugin.Save();
        }

        Percent("Opacity", ref c.Opacity);
        if (c.Layout == Layout.Blocks)
            Percent("Block opacity", ref c.BlockOpacity);

        Section("Window");
        Check("Fade when idle", ref c.FadeWhenIdle, "Only the background fades.");
        var locked = c.Locked && c.Docks.TrueForAll(d => d.Locked);
        Check("Lock every window", ref locked, "The lock button along the top only locks its own window.", () => c.LockAll(locked));
        var through = c.ClickThrough && c.Docks.TrueForAll(d => d.ClickThrough);
        Check(
            "Click through every window",
            ref through,
            "The mouse only reaches the game. The button along the top does it for one window, and switches it off again.",
            () => c.ClickThroughAll(through)
        );
        Check("Show in group pose", ref c.ShowInGpose, "When off, Enter still opens it.");
        Check("Hide the game's chat", ref c.HideNative);
        NeedsChat2Off();
        if (Button("Reset window positions"))
            plugin.ResetPlaces();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Brings every window and bubble back on screen.\n/murmur reset does the same.");
        if (c is { HideNative: true, TakeKeys: false })
            ImGui.TextDisabled("Enter opens the hidden chat. Turn on the chat keys in Typing.");

        Section("Duties");
        DutyPart(c);

        Section("Server info bar");
        BarPart(c);
    }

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

    private void DutyPart(Configuration c)
    {
        Check("Use a smaller chat in duties", ref c.DutyMode, "Has its own size and position.");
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
        Check("Show it below the text box", ref c.BarInChat);
        if (!c.BarInChat)
            return;
        using var indent = ImRaii.PushIndent();
        Check("Time", ref c.BarTime, "Click it to switch between local, server and Eorzea time.");
        LongList("bar", () =>
        {
            foreach (var entry in ServerBar.Entries.OrderBy(e => e.Title))
            {
                var on = plugin.ServerBar.Has(entry);
                Check(entry.Title, ref on, "", () => c.BarEntries[entry.Title] = on);
            }
        });
    }

    private void ColourPage(Configuration c)
    {
        Section("Theme");
        if (c.Theme != Theme.OwnName)
        {
            if (ImGui.Button(c.MyTheme.Bg == 0 ? $"Customise {plugin.Theme.Name}" : "Use custom theme"))
                StartOwn(c);
        }
        else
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
                if (ImGui.Button(t.Name))
                {
                    c.MyTheme = t.Copy();
                    plugin.Restyle();
                    plugin.Save();
                }
            }
        }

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
        if (ImGui.BeginTable("channels", 3))
        {
            foreach (
                var conv in new[] { Convs.Near, Convs.Company, Convs.Party, "ls1", "cw1", "tell:@", Convs.Novice, Convs.Pvp, Convs.Alerts }
            )
                Picked(
                    conv switch
                    {
                        Convs.Near => "Say",
                        "ls1" => "Linkshells",
                        "cw1" => "Cross-world LS",
                        "tell:@" => "Tells",
                        _ => Names.Of(conv),
                    },
                    Theme.Key(conv),
                    plugin.Theme.Colour(conv)
                );
            Picked("Yell", "yell", plugin.Theme.Colour("", Dalamud.Game.Text.XivChatType.Yell));
            Picked("Shout", "shout", plugin.Theme.Colour("", Dalamud.Game.Text.XivChatType.Shout));
            Picked("Emotes", "emote", plugin.Theme.Colour("", Dalamud.Game.Text.XivChatType.StandardEmote));
            ImGui.EndTable();
        }

        if (c.Colours.Count > 0 && ImGui.Button("Reset to theme colours"))
        {
            c.Colours.Clear();
            plugin.Restyle();
            plugin.Save();
        }
        Section("Players");
        if (c.PeopleColours.Count == 0 && c.PeopleLooks.Count == 0)
            ImGui.TextDisabled("Click a name in chat to set its colour.");
        LongList("people", People);

        void People()
        {
            foreach (var (who, colour) in c.PeopleColours.ToList())
            {
                using var id = ImRaii.PushId(who);
                var now = colour;
                if (Names.Mask.On)
                {
                    UI.Draw.Words(Names.Mask.Name(who.Split('@')[0]));
                    ImGui.SameLine();
                }
                if (Colours.Edit((Names.Mask.On ? "" : who.Replace("@", ", ")) + "##c", ref now, out var done))
                {
                    c.PeopleColours[who] = now;
                    plugin.Restyle();
                }
                if (done)
                    plugin.Save();
                ImGui.SameLine();
                if (ImGui.SmallButton("Remove"))
                    Remove(who);
            }

            foreach (var who in c.PeopleLooks.Keys.Where(k => !c.PeopleColours.ContainsKey(k)).ToList())
            {
                using var id = ImRaii.PushId(who);
                var (name, world) = (who.Split('@')[0], who.Split('@')[^1]);
                UI.Draw.Words(Names.Mask.On ? Names.Mask.Name(name) : $"{name}, {world}");
                ImGui.SameLine();
                if (ImGui.SmallButton("Remove"))
                    Remove(who);
            }
        }

        void Remove(string who)
        {
            c.PeopleColours.Remove(who);
            c.PeopleLooks.Remove(who);
            plugin.Restyle();
            plugin.Save();
        }

        void Own(string label, ref uint colour)
        {
            ImGui.TableNextColumn();
            if (Colours.Edit(label, ref colour, out var done))
                plugin.Restyle();
            if (done)
                plugin.Save();
        }

        void Picked(string label, string key, uint shown)
        {
            ImGui.TableNextColumn();
            if (Colours.Edit(label + "##" + key, ref shown, out var done))
            {
                c.Colours[key] = shown;
                plugin.Restyle();
            }
            if (done)
                plugin.Save();
        }
    }
}
