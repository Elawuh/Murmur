using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace Murmur.UI;

public static class IconGrid
{
    // The first one is for having none picked.
    public static bool Draw(Theme t, ref int icon, FontAwesomeIcon none, string tip, int across = 8)
    {
        var side = UI.Draw.Px(24);
        var picked = false;
        for (var i = -1; i < SettingsWindow.Icons.Length; i++)
        {
            var one = i < 0 ? FontAwesomeIcon.None : SettingsWindow.Icons[i];
            if (i >= 0 && (i + 1) % across > 0)
                ImGui.SameLine(0, UI.Draw.Px(2));
            using var id = ImRaii.PushId(i);
            var at = ImGui.GetCursorScreenPos();
            var on = icon == (int)one;
            var hit = ImGui.InvisibleButton("icon", new Vector2(side));
            if (on || ImGui.IsItemHovered())
                UI.Draw.List.AddRectFilled(at, at + new Vector2(side), on ? t.Accent : t.Raise, UI.Draw.Px(6));
            if (i < 0 && ImGui.IsItemHovered())
                UI.Draw.Tip(tip);
            UI.Draw.Icon(i < 0 ? none : one, at + new Vector2(side / 2), on ? t.On : t.Ink, UI.Draw.Px(12));
            if (hit)
                (icon, picked) = ((int)one, true);
        }

        return picked;
    }
}
