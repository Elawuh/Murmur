using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;
using Murmur.Game;

namespace Murmur.UI;

public sealed partial class ActionsWindow
{
    private bool shared,
        insist;
    private int over = -1;
    private List<MacroInfo> there = [];

    private void MacroButtons(CustomCommand c, bool wrong)
    {
        var back = plugin.Macros.HasPlace(c);
        if (back)
        {
            if (Pill(insist ? "Replace it?" : $"Save to {Place(c.Shared, c.Slot)}", FontAwesomeIcon.Save, true, wrong))
                SaveBack(c);
            ImGui.SameLine();
        }

        if (Pill(back ? "Elsewhere" : "Save to game", back ? FontAwesomeIcon.Th : FontAwesomeIcon.Save, !back, wrong))
            Look("save");
        Slots("save", at =>
        {
            if (there.Exists(m => m.Index == at) && over != at)
            {
                over = at;
                return false;
            }

            said = plugin.Macros.Save(c, shared, at) ?? $"Saved as {Place(shared, at)}.";
            insist = false;
            plugin.SaveQuietly();
            return true;
        });
        ImGui.SameLine();
        if (!Pill("Copy", FontAwesomeIcon.Copy, off: wrong))
            return;
        UI.Draw.Copy(string.Join('\n', c.Lines().Select(Emoji.ToShortcodes)));
        said = "Copied. Paste it into the game's macro window.";
    }

    private static string Place(bool shared, int at) => $"{(shared ? "shared" : "individual")} {at}";

    // Not over something that was changed in the game since, unless asked twice.
    private void SaveBack(CustomCommand c)
    {
        if (!insist && !plugin.Macros.Unchanged(c))
        {
            (insist, said) = (true, "That place was changed in the game since.");
            return;
        }

        insist = false;
        said = plugin.Macros.Save(c, c.Shared, c.Slot) ?? $"Saved as {Place(c.Shared, c.Slot)}.";
        plugin.SaveQuietly();
    }

    private void FromGame(float wide)
    {
        if (Pill("From the game", FontAwesomeIcon.Download, wide: wide))
            Look("load");
        Slots("load", at =>
        {
            if (there.Find(m => m.Index == at) is not { } macro)
                return false;
            var c = plugin.Macros.Load(macro);
            // Already here, perhaps with changes that aren't saved yet.
            var had = Listed.FirstOrDefault(o => (o.Slot, o.Shared, o.Owner, o.Kept) == (c.Slot, c.Shared, c.Owner, c.Kept));
            if (had is null)
                All.Add(c);
            c = had ?? c;
            Pick(c);
            plugin.SaveQuietly();
            return true;
        });
    }

    private void Look(string popup)
    {
        (there, over) = (plugin.Macros.All(shared), -1);
        ImGui.OpenPopup(popup);
    }

    // The 100 places as the game shows them, ten in a row.
    private void Slots(string name, Func<int, bool> pick)
    {
        using var pad = Roomy();
        using var popup = ImRaii.Popup(name);
        if (!popup)
            return;
        foreach (var all in new[] { false, true })
        {
            if (Pill(all ? "Shared" : "Individual", all ? FontAwesomeIcon.Users : FontAwesomeIcon.User, shared == all))
            {
                shared = all;
                (there, over) = (plugin.Macros.All(shared), -1);
            }

            if (!all)
                ImGui.SameLine();
        }

        var (t, side) = (plugin.Theme, UI.Draw.Px(26));
        for (var i = 0; i < 100; i++)
        {
            if (i % 10 > 0)
                ImGui.SameLine(0, UI.Draw.Px(3));
            using var id = ImRaii.PushId(i);
            var at = ImGui.GetCursorScreenPos();
            var hit = ImGui.InvisibleButton("slot", new Vector2(side));
            var hover = ImGui.IsItemHovered();
            var macro = there.Find(m => m.Index == i);
            UI.Draw.List.AddRectFilled(
                at,
                at + new Vector2(side),
                over == i ? t.Accent
                    : hover ? t.Raise
                    : Theme.Alpha(t.Raise, 0.45f),
                UI.Draw.Px(5)
            );
            if (macro is null)
                UI.Draw.Centred(at, new Vector2(side), t.Dim, i.ToString(), true);
            else
                UI.Draw.GameIcon(macro.Icon, at + new Vector2(UI.Draw.Px(2)), new Vector2(side - UI.Draw.Px(4)));
            if (hover && macro is not null)
                UI.Draw.Tip(macro.Name);
            if (hit && pick(i))
                ImGui.CloseCurrentPopup();
        }

        if (there.Find(m => m.Index == over) is { } old)
            UI.Draw.Words(UI.Draw.Fit($"Click again to replace \"{old.Name}\".", side * 11), t.Accent);
        else
            ImGui.TextDisabled(name == "save" ? "Pick a place for it." : "Pick one to change it here.");
    }
}
