using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using Murmur.Core;

namespace Murmur.Game;

public sealed unsafe class KeyTakeover(Plugin plugin)
{
    private readonly Dictionary<int, bool> wasDown = [];
    private Dictionary<int, VirtualKey> keys = [];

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

    // The game numbers some keys its own way, the slash among them.
    public static Dictionary<int, VirtualKey> FromGame(IKeyState state)
    {
        var found = new Dictionary<int, VirtualKey>();
        foreach (var key in state.GetValidVirtualKeys())
            if (state.TryGetSeVirtualKey(key, out var game))
                found[game] = key;
        return found;
    }

    public void Update()
    {
        var ui = UIInputData.Instance();
        var atk = RaptureAtkModule.Instance();
        if (ui == null || atk == null)
            return;
        if (keys.Count == 0)
        {
            keys = FromGame(Svc.Keys);
            Svc.Log.Info("Chat opens with {Chat}, commands with {Command}", Name(ui, InputId.CMD_CHAT), Name(ui, InputId.CMD_COMMAND));
        }

        if (!plugin.TakesInput)
            return;
        var typing = ImGui.GetIO().WantTextInput || atk->IsTextInputActive();

        foreach (var (id, target, text) in Binds)
        {
            var bind = ui->GetKeybind(id);
            if (bind == null)
                continue;
            foreach (var key in bind->KeySettings)
            {
                if (key.Key == 0 || !keys.TryGetValue((int)key.Key, out var vk))
                    continue;
                var slot = ((int)id << 8) | (int)vk;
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

    private string Name(UIInputData* ui, InputId id)
    {
        var bind = ui->GetKeybind(id);
        if (bind == null)
            return "nothing";
        var names = new List<string>();
        foreach (var key in bind->KeySettings)
            if (key.Key != 0)
                names.Add(keys.TryGetValue((int)key.Key, out var vk) ? vk.ToString() : $"unknown key {(int)key.Key}");
        return names.Count > 0 ? string.Join(" or ", names) : "nothing";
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
