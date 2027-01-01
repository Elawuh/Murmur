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
    private bool enterDown;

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
        // The game has each of these twice, to write one message or to stay in the channel. Here both stay.
        (InputId.CMD_REPLY_ALWAYS, null, "/r "),
        (InputId.CMD_SAY_ALWAYS, Target.Say, ""),
        (InputId.CMD_PARTY_ALWAYS, new(Chan.Party), ""),
        (InputId.CMD_SHOUT_ALWAYS, new(Chan.Shout), ""),
        (InputId.CMD_YELL_ALWAYS, new(Chan.Yell), ""),
        (InputId.CMD_FREECOM_ALWAYS, new(Chan.FreeCompany), ""),
        (InputId.CMD_ALLIANCE_ALWAYS, new(Chan.Alliance), ""),
        (InputId.CMD_BEGINNER_ALWAYS, new(Chan.Novice), ""),
        (InputId.PVPTEAM_CHAT_ALWAYS, new(Chan.PvpTeam), ""),
        .. Enumerable.Range(1, 8).Select(i => (InputId.CMD_LINKSHELL_1_ALWAYS + (i - 1), (Target?)new Target(Chan.Linkshell, i), "")),
        .. Enumerable
            .Range(1, 8)
            .Select(i => (InputId.CMD_CWLINKSHELL_1_ALWAYS + (i - 1), (Target?)new Target(Chan.CrossLinkshell, i), "")),
    ];

    // To the next linkshell, or the one before.
    private static readonly Dictionary<InputId, (Chan Chan, int Step)> Rounds = new()
    {
        [InputId.CMD_LINKSHELL] = (Chan.Linkshell, 1),
        [InputId.CMD_LINKSHELL_REV] = (Chan.Linkshell, -1),
        [InputId.CMD_LINKSHELL_ALWAYS] = (Chan.Linkshell, 1),
        [InputId.CMD_LINKSHELL_REV_ALWAYS] = (Chan.Linkshell, -1),
        [InputId.CMD_CWLINKSHELL] = (Chan.CrossLinkshell, 1),
        [InputId.CMD_CWLINKSHELL_REV] = (Chan.CrossLinkshell, -1),
        [InputId.CMD_CWLINKSHELL_ALWAYS] = (Chan.CrossLinkshell, 1),
        [InputId.CMD_CWLINKSHELL_ALWAYS_REV] = (Chan.CrossLinkshell, -1),
    };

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
        UI.StreamView.HoldCopy();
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
        if (EnterWith(typing))
            return;

        foreach (var (id, target, text) in Binds)
            if (Held(ui, id, typing, out var pressed))
            {
                if (pressed && !(target is null && text.Length == 0 && plugin.Window.EnterTo("")))
                    plugin.Window.Focus(target, text);
                return;
            }
        foreach (var (id, (chan, step)) in Rounds)
            if (Held(ui, id, typing, out var pressed))
            {
                if (pressed)
                    Next(chan, step);
                return;
            }
    }

    // Enter with Shift, Ctrl or Alt held, for the ones that were given a tab.
    public bool EnterWith(bool typing)
    {
        var down = Svc.Keys[VirtualKey.RETURN];
        var pressed = down && !enterDown;
        enterDown = down;
        if (!down || typing)
            return false;
        var with = Modifiers() switch
        {
            KeyModifierFlag.Shift => "Shift",
            KeyModifierFlag.Ctrl => "Ctrl",
            KeyModifierFlag.Alt => "Alt",
            _ => "",
        };
        if (with.Length == 0 || !plugin.Config.EnterOpens.ContainsKey(with))
            return false;
        Svc.Keys[VirtualKey.RETURN] = false;
        if (pressed && !plugin.Window.EnterTo(with))
            plugin.Window.Focus(null, "");
        return true;
    }

    private void Next(Chan chan, int step)
    {
        var kind = chan == Chan.Linkshell ? "ls" : "cw";
        var mine = GameActions.Linkshells().Where(c => c.StartsWith(kind, StringComparison.Ordinal)).Select(c => c[2] - '0').ToList();
        if (Step(mine, plugin.Window.Input.Target is { } t && t.Chan == chan ? t.Index : 0, step) is > 0 and var next)
            plugin.Window.Focus(new Target(chan, next), "");
        else
            plugin.Window.Input.Fail("You aren't in a linkshell of that kind.");
    }

    // From none, it starts at the first one, or at the last when going back.
    public static int Step(List<int> mine, int now, int step)
    {
        if (mine.Count == 0)
            return 0;
        var at = mine.IndexOf(now);
        return at < 0 ? mine[step > 0 ? 0 : ^1] : mine[(at + step + mine.Count) % mine.Count];
    }

    private bool Held(UIInputData* ui, InputId id, bool typing, out bool pressed)
    {
        pressed = false;
        var bind = ui->GetKeybind(id);
        if (bind == null)
            return false;
        foreach (var key in bind->KeySettings)
        {
            if (key.Key == 0 || !keys.TryGetValue((int)key.Key, out var vk))
                continue;
            var slot = ((int)id << 8) | (int)vk;
            var down = Svc.Keys[vk] && Modifiers() == key.KeyModifier;
            pressed = down && !wasDown.GetValueOrDefault(slot);
            wasDown[slot] = down;
            if (!down || typing)
                continue;
            // Hold the key back from the game, or it would open its own chat box as well.
            Svc.Keys[vk] = false;
            return true;
        }
        return false;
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
