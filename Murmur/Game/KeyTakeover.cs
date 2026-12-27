using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using Murmur.Core;

namespace Murmur.Game;

public sealed unsafe class KeyTakeover(Plugin plugin)
{
    private readonly Dictionary<int, bool> wasDown = [];

    private static readonly (InputId Id, Target? Target, string Text)[] Binds =
    [
        (InputId.CMD_CHAT, null, ""),
        (InputId.CMD_COMMAND, null, "/"),
        (InputId.CMD_REPLY, null, "/r "),
        (InputId.CMD_SAY, Target.Say, ""),
        (InputId.CMD_PARTY, new(Chan.Party), ""),
        (InputId.CMD_SHOUT, new(Chan.Shout), ""),
        (InputId.CMD_YELL, new(Chan.Yell), ""),
        (InputId.CMD_FREECOM, new(Chan.FreeCompany), ""),
        (InputId.CMD_ALLIANCE, new(Chan.Alliance), ""),
        (InputId.CMD_BEGINNER, new(Chan.Novice), ""),
        (InputId.PVPTEAM_CHAT, new(Chan.PvpTeam), ""),
        .. Enumerable.Range(1, 8).Select(i => (InputId.CMD_LINKSHELL_1 + (i - 1), (Target?)new Target(Chan.Linkshell, i), "")),
        .. Enumerable.Range(1, 8).Select(i => (InputId.CMD_CWLINKSHELL_1 + (i - 1), (Target?)new Target(Chan.CrossLinkshell, i), "")),
    ];

    public void Update()
    {
        if (!plugin.TakesInput)
            return;
        var ui = UIInputData.Instance();
        var atk = RaptureAtkModule.Instance();
        if (ui == null || atk == null)
            return;
        var typing = ImGui.GetIO().WantTextInput || atk->IsTextInputActive();

        foreach (var (id, target, text) in Binds)
        {
            var bind = ui->GetKeybind(id);
            if (bind == null)
                continue;
            foreach (var key in bind->KeySettings)
            {
                var vk = (int)key.Key;
                if (vk == 0 || !Svc.Keys.IsVirtualKeyValid(vk))
                    continue;
                var slot = ((int)id << 8) | vk;
                var down = Svc.Keys[vk] && Modifiers() == key.KeyModifier;
                var pressed = down && !wasDown.GetValueOrDefault(slot);
                wasDown[slot] = down;
                if (!down || typing)
                    continue;
                // Hold the key back from the game, or it would open its own chat box as well.
                Svc.Keys[vk] = false;
                if (pressed)
                    plugin.Window.Focus(target, text);
                return;
            }
        }
    }

    private static KeyModifierFlag Modifiers()
    {
        var m = KeyModifierFlag.None;
        if (Svc.Keys[VirtualKey.SHIFT])
            m |= KeyModifierFlag.Shift;
        if (Svc.Keys[VirtualKey.CONTROL])
            m |= KeyModifierFlag.Ctrl;
        if (Svc.Keys[VirtualKey.MENU])
            m |= KeyModifierFlag.Alt;
        return m;
    }
}
