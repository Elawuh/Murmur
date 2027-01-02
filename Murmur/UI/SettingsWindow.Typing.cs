using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void GroupNames(string label, ref bool shells, ref bool company, string shell, string fc)
    {
        Label(label);
        Learn(label, "Linkshells and free company.");
        using var id = ImRaii.PushId(label);
        if (ImGui.Checkbox("Linkshells", ref shells))
            plugin.Save();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip($"When off, {shell}.");
        ImGui.SameLine();
        if (ImGui.Checkbox("Free company", ref company))
            plugin.Save();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip($"When off, {fc}.");
    }

    private void Sending(Configuration c)
    {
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
                        SendKey.Ctrl => "Ctrl+Enter sends, Shift+Enter starts a new message.",
                        SendKey.Shift => "Shift+Enter sends, Ctrl+Enter starts a new message.",
                        _ => "Both start a new message.",
                    }
                );
            ImGui.SameLine();
        }

        ImGui.NewLine();
        Check("Confirm Shout, Yell and FC", ref c.AskFirst, "When your last message went somewhere else.");
        Check("Keep messages sent too fast", ref c.TakeBack, "They follow in order.");
        StayHome(c);
        PopoutInput(c);
    }

    private void TextBox(Configuration c)
    {
        GroupNames("Names on button", ref c.ShellOnButton, ref c.CompanyOnButton, "CW1", "FC");
        GroupNames("Names in text box", ref c.ShellInBox, ref c.CompanyInBox, "\"Message CW1\"", "\"Message Free Company\"");
        Check("Outline while typing", ref c.TypingOutline, "In your accent colour.");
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
        if (!c.CatsFound)
            return;
        Label("Cat mode");
        foreach (var mode in Enum.GetValues<Text.CatMode>())
        {
            if (Choice(mode.ToString(), c.CatMode == mode))
            {
                (c.CatMode, c.CatCaught) = (mode, true);
                plugin.Save();
            }
            if (mode != Text.CatMode.Off && ImGui.IsItemHovered())
                UI.Draw.Tip(
                    mode == Text.CatMode.Nyan ? "Cat puns. Or /nyan for one message." : "Only cat noises. Or /meow for one message."
                );
            ImGui.SameLine();
        }

        ImGui.NewLine();
        Check("Keep the cat", ref c.CatStays, "It walks along the text box.", () => c.CatCaught = true);
    }

    private void Suggesting(Configuration c)
    {
        Check("Autocomplete", ref c.Suggests, "When off, Tab still opens it.");
        Check("Hold Ctrl to pick by number", ref c.CtrlNumbers);
        Check("Switch channel with /p, /fc", ref c.SwitchAsTyped);
        Check("Space before / sends as text", ref c.SpaceIsText, "For lines like /shrug.");
        Check("Show what <t> and <item> are", ref c.ShowMeant, "Above the text box.");
        Check("Raise plugin windows", ref c.RaiseWindows, "When a command's window is behind others.");
    }

    private void Sounds(Configuration c)
    {
        Check("Typing sounds", ref c.TypingSounds, "When you start and stop.");
        Check("Menu and button sounds", ref c.MenuSounds);
    }

    private void PopoutInput(Configuration c)
    {
        Check("Text box in popouts", ref c.PanelInput, "Or right-click a popout's name.");
    }

    private const string LastWindow = "Last window",
        LastTell = "Last tell";

    private void EnterOpens(Configuration c, string with, string label)
    {
        if (!c.TakeKeys)
            return;
        const string Current = "Current tab";
        var none = with.Length == 0 ? Current : "Nothing";
        c.EnterOpens.TryGetValue(with, out var now);
        Label(label);
        ImGui.SetNextItemWidth(UI.Draw.Px(180));
        var shown = now switch
        {
            null => none,
            Configuration.LastWindow => LastWindow,
            Convs.AnyTell => LastTell,
            _ => Names.Of(now),
        };
        using var combo = ImRaii.Combo("##enter" + with, shown, ImGuiComboFlags.HeightLargest);
        if (!combo)
        {
            if (with.Length > 0 && ImGui.IsItemHovered())
                UI.Draw.Tip("While you aren't typing.");
            return;
        }

        Choices(with, none, LastTell);
        if (now is null or Configuration.LastWindow)
            return;
        ImGui.Separator();
        using var menu = ImRaii.Menu("If not available");
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Like a hidden tab, or no tell since you logged in.");
        if (menu)
            Choices(Configuration.Otherwise + with, Current, "Older tell");

        void Choices(string key, string first, string tell)
        {
            var chosen = c.EnterOpens.GetValueOrDefault(key);
            if (ImGui.Selectable(first, chosen is null))
            {
                c.EnterOpens.Remove(key);
                plugin.Save();
            }

            Offer(LastWindow, Configuration.LastWindow);
            if (ImGui.IsItemHovered())
                UI.Draw.Tip("The one you last typed in.");
            Offer(tell, Convs.AnyTell);
            ImGui.Separator();
            foreach (var t in plugin.Window.Every().ToList())
                if (t == Convs.Home || Convs.IsTab(t) || (!Convs.IsTell(t) && Names.ReplyTarget(t) is not null))
                    Offer(Names.Of(t), t);

            void Offer(string name, string conv)
            {
                if (!ImGui.Selectable($"{name}##{conv}", chosen == conv))
                    return;
                c.EnterOpens[key] = conv;
                plugin.Save();
            }
        }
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
