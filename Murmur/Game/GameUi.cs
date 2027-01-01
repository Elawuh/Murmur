using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Murmur.Game;

// What the game itself shows of its interface right now.
public static unsafe class GameUi
{
    private static readonly string[] Always = ["_ParameterWidget", "_NaviMap", "_MainCommand", "_Exp", "_DTR"];

    // Scenes count as cutscenes from before the interface goes until after it is back, and some never hide it at all.
    public static Func<bool> Up = () => !Svc.GameGui.GameUiHidden && Shows(UiFlags.Hud) && Always.Any(Visible);

    public static Func<bool> HasChat = () => !Svc.GameGui.GameUiHidden && Shows(UiFlags.Chat);

    private static bool Shows(UiFlags part)
    {
        var all = RaptureAtkUnitManager.Instance();
        return all != null && all->IsUiFlagsSet(part);
    }

    private static bool Visible(string name)
    {
        var a = Svc.GameGui.GetAddonByName<AtkUnitBase>(name);
        return a != null && a->IsReady && a->IsVisible;
    }
}
