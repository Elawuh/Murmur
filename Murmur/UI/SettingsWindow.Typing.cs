using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void Typing(Configuration c)
    {
        Section("Opening and sending");
        Check("Open with Enter and chat keys", ref c.TakeKeys, "Uses the game's keybinds.");
        NeedsChat2Off();
        EnterOpens(c, "", "Enter opens");
        foreach (var with in new[] { "Shift", "Ctrl", "Alt" })
            EnterOpens(c, with, with + "+Enter opens");
        Check("Keep typing after sending", ref c.KeepFocus, "Escape stops.");
        Label(c.KeepFocus ? "Send and stop" : "Send and keep on");
        foreach (var (key, name) in new[] { (SendKey.Ctrl, "Ctrl+Enter"), (SendKey.Shift, "Shift+Enter"), (SendKey.Off, "Off") })
        {
            if (Choice(name, c.OtherSend == key))
            {
                c.OtherSend = key;
                plugin.Save();
            }
            if (ImGui.IsItemHovered())
                UI.Draw.Tip(
                    key switch
                    {
                        SendKey.Ctrl => "Shift+Enter starts a new message.",
                        SendKey.Shift => "Ctrl+Enter starts a new message.",
                        _ => "Both start a new message.",
                    }
                );
            ImGui.SameLine();
        }

        ImGui.NewLine();
        Check("Confirm Shout, Yell and FC", ref c.AskFirst, "When you last talked elsewhere.");
        Check("Keep messages sent too fast", ref c.TakeBack, "They follow in order.");
        StayHome(c);
        PopoutInput(c);

        Section("Text box");
        Label("Message preview");
        foreach (
            var (when, name) in new[]
            {
                (PreviewWhen.Changed, "Emoji and phrases"),
                (PreviewWhen.Always, "Always"),
                (PreviewWhen.Off, "Off"),
            }
        )
        {
            if (Choice(name, c.WritingPreview == when))
            {
                c.WritingPreview = when;
                plugin.Save();
            }
            ImGui.SameLine();
        }

        ImGui.NewLine();
        Label("Character count");
        foreach (var (kind, name) in new[] { (RoomLeft.Number, "Number"), (RoomLeft.Bar, "Bar"), (RoomLeft.Off, "Off") })
        {
            if (Choice(name, c.RoomLeft == kind))
            {
                c.RoomLeft = kind;
                plugin.Save();
            }
            ImGui.SameLine();
        }

        ImGui.NewLine();
        Label("Long messages");
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        if (ImGui.SliderFloat("##pause", ref c.HeldPause, ChatInput.LeastPause, 5, "%.1f s between parts"))
            c.HeldPause = Math.Clamp(c.HeldPause, ChatInput.LeastPause, 5);
        if (ImGui.IsItemDeactivatedAfterEdit())
            plugin.Save();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("While you hold Enter.");

        Section("Commands and suggestions");
        Check("Autocomplete", ref c.Suggests, "Tab still opens it.");
        Check("Hold Ctrl to pick by number", ref c.CtrlNumbers);
        Check("Switch channel with /p, /fc", ref c.SwitchAsTyped);
        Check("Space before / sends as text", ref c.SpaceIsText, "For lines like /shrug.");
        Check("Show what <t> and <item> are", ref c.ShowMeant, "Above the text box.");
        Check("Raise plugin windows", ref c.RaiseWindows, "When a command's window is behind others.");

        Section("Sounds");
        Check("Typing sounds", ref c.TypingSounds, "When you start and stop.");
        Check("Menu and button sounds", ref c.MenuSounds);

        Section("Spelling");
        Spelling(c);
    }

    private void PopoutInput(Configuration c)
    {
        Check("Text box in popouts", ref c.PanelInput, "Or right-click a popout's name.");
    }

    private void EnterOpens(Configuration c, string with, string label)
    {
        if (!c.TakeKeys)
            return;
        var plain = with.Length == 0;
        var none = plain ? "Current tab" : "Nothing";
        c.EnterOpens.TryGetValue(with, out var now);
        var last = plain && now is null && c.EnterLast;
        Label(label);
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        using var combo = ImRaii.Combo(
            "##enter" + with,
            last ? "Last window"
                : now is null ? none
                : Called(now)
        );
        if (!combo)
        {
            if (!plain && ImGui.IsItemHovered())
                UI.Draw.Tip("While you aren't typing.");
            return;
        }

        if (ImGui.Selectable(none, now is null && !last))
            Pick(null, false);
        if (plain && ImGui.Selectable("Last window", last))
            Pick(null, true);
        if (plain && ImGui.IsItemHovered())
            UI.Draw.Tip("The popout you last typed in.");

        Offer(Convs.AnyTell);
        ImGui.Separator();
        foreach (var t in plugin.Window.Every().ToList())
            if (t == Convs.Home || Convs.IsTab(t) || (!Convs.IsTell(t) && Names.ReplyTarget(t) is not null))
                Offer(t);

        void Offer(string conv)
        {
            if (ImGui.Selectable($"{Called(conv)}##{conv}", now == conv))
                Pick(conv, false);
        }

        void Pick(string? conv, bool lastWindow)
        {
            if (conv is null)
                c.EnterOpens.Remove(with);
            else
                c.EnterOpens[with] = conv;
            if (plain)
                c.EnterLast = lastWindow;
            plugin.Save();
        }

        static string Called(string conv) => conv == Convs.AnyTell ? "Last tell" : Names.Of(conv);
    }

    private void StartSpelling()
    {
        if (plugin.Config.Spelling)
            plugin.Spelling.Use(plugin.Config.SpellLanguage);
    }

    private void Spelling(Configuration c)
    {
        var s = plugin.Spelling;
        Check("Check spelling", ref c.Spelling, "Right-click a word to fix it.", StartSpelling);
        if (!c.Spelling)
            return;
        if (s.Broken)
        {
            ImGui.TextDisabled("The Windows spell checker isn't available.");
            return;
        }

        Check("Autocorrect", ref c.AutoCorrect, "Backspace undoes it.");
        Label("Language");
        ImGui.SetNextItemWidth(UI.Draw.Px(300));
        using (
            var combo = ImRaii.Combo(
                "##language",
                c.SpellLanguage.Length == 0 ? $"Same as Windows ({LanguageName(s.Language)})" : LanguageName(c.SpellLanguage)
            )
        )
            if (combo)
                foreach (var l in s.Languages.Prepend(""))
                    if (ImGui.Selectable((l.Length == 0 ? "Same as Windows" : LanguageName(l)) + "##" + l, c.SpellLanguage == l))
                    {
                        c.SpellLanguage = l;
                        s.Use(l);
                        plugin.Save();
                    }

        if (c.OwnWords.Count == 0)
            return;
        Label("Added words");
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        using var words = ImRaii.Combo("##own", c.OwnWords.Count == 1 ? "1 word" : $"{c.OwnWords.Count} words");
        if (!words)
            return;
        ImGui.TextDisabled("Click to remove");
        foreach (var w in c.OwnWords.Order().ToList())
            if (ImGui.Selectable(w, false, ImGuiSelectableFlags.DontClosePopups))
            {
                c.OwnWords.Remove(w);
                s.Refresh();
                plugin.Save();
            }
    }

    private static string LanguageName(string tag)
    {
        if (tag.Length == 0)
            return "…";
        try
        {
            return System.Globalization.CultureInfo.GetCultureInfo(tag).EnglishName;
        }
        catch (System.Globalization.CultureNotFoundException)
        {
            return tag;
        }
    }
}
