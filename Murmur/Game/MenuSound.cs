using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Murmur.Game;

// Murmur's own menus, windows and buttons sound like the ones of the game.
public sealed class MenuSound
{
    // The ones of its windows, for when the menu hasn't said which.
    public const uint Opens = 23,
        Closes = 24,
        Click = 1;

    public Action<uint> Play = PlayInGame;

    private int menus,
        windows = -1;
    private bool clicked;
    private (uint Id, bool Clicks) held;

    // Windows is how many of those are open that open like the game's own.
    public void Update(bool wanted, int windowsNow)
    {
        var (menusBefore, windowsBefore) = (menus, windows < 0 ? windowsNow : windows);
        (menus, windows) = (Count(), windowsNow);
        var more = windows != windowsBefore ? windows - windowsBefore : menus - menusBefore;
        // What a click opens or closes, now or in the next frame, is heard instead of the click.
        var sound =
            more > 0 ? Opens
            : more < 0 ? Closes
            : clicked ? Click
            : 0;
        clicked = Clicks() && more == 0;
        if (wanted && sound != 0)
            Play(sound);
    }

    // Whether a button, a tab or anything else like that was just clicked. Not a text box, nor something dragged.
    private bool Clicks()
    {
        var g = ImGui.GetCurrentContext();
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (g.ActiveId != held.Id)
                held = (g.ActiveId, g.ActiveId != 0 && IsOurs(g.ActiveIdWindow));
            else if (g.ActiveIdHasBeenEditedBefore || g.InputTextState.ID == g.ActiveId)
                held.Clicks = false;
            return false;
        }

        var (id, clicks) = held;
        held = default;
        var far = ImGui.GetIO().MouseDragThreshold;
        return clicks && (g.HoveredId == id || g.HoveredIdPreviousFrame == id) && ImGui.GetIO().MouseDragMaxDistanceSqr[0] < far * far;
    }

    // Not what is inside a menu.
    private static unsafe int Count()
    {
        ref var all = ref ImGui.GetCurrentContext().OpenPopupStack;
        var n = 0;
        for (var i = 0; i < all.Size; i++)
            if ((ImGuiWindowPtr)all[i].Window is var w && !w.IsNull && IsMenu(NameOf(w)) && IsOurs(w))
                n++;
        return n;
    }

    private static bool IsMenu(string name) => name.StartsWith("##Popup") || name.StartsWith("##Combo");

    private static bool IsOurs(ImGuiWindowPtr window)
    {
        for (var w = window; !w.IsNull; w = w.ParentWindow)
            if (NameOf(w).Contains("###Murmur", StringComparison.Ordinal))
                return true;
        return false;
    }

    private static unsafe string NameOf(ImGuiWindowPtr w) =>
        System.Text.Encoding.UTF8.GetString(
            System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpanFromNullTerminated(w.Handle->Name)
        );

    private static unsafe void PlayInGame(uint sound)
    {
        if (sound == Opens)
        {
            var menu = Svc.GameGui.GetAddonByName<AtkUnitBase>("ContextMenu");
            if (menu != null && menu->ShowSoundEffectId > 0)
                sound = (uint)menu->ShowSoundEffectId;
        }

        UIGlobals.PlaySoundEffect(sound);
    }
}
