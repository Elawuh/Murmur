using System.Text.RegularExpressions;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Murmur.Core;

namespace Murmur.Game;

// "Send Tell", "Chat" in the linkshell windows, chat keys Murmur doesn't know and controllers all open the game's chat
// box. Some pick a channel first, others write "/tell Name@World" into the box, but all of them tell the chat window
// about it in the same way.
public sealed unsafe partial class OpenCatcher : IDisposable
{
    // What the chat window is told first when it opens.
    private const int Opens = 5;
    private const int NoTempChannel = -2;

    // The channel the game would write to. Picked: only for this one message. Plain: opened with the key for just chat.
    public readonly record struct Channel(int Kind, ulong Id, string Name = "", string World = "", bool Picked = false, bool Plain = false);

    private readonly Plugin plugin;
    private (Target? To, string Text)? waiting;
    private (int Kind, ulong Id) before = (-1, 0);

    // Other plugins only tell the game who the next message is for, and leave the chat box closed.
    private const int Settled = 3;
    private readonly Hook<RaptureShellModule.Delegates.SetContextTellTarget>? hook;
    private (Target To, int Left)? told;

    public Func<Channel?> Current = ReadChannel;

    public OpenCatcher(Plugin plugin)
    {
        this.plugin = plugin;
        Svc.Addons.RegisterListener(AddonEvent.PreRefresh, "ChatLog", OnRefresh);
        var address = (nint)RaptureShellModule.MemberFunctionPointers.SetContextTellTarget;
        if (address == 0)
            return;
        hook = Svc.Hooks.HookFromAddress<RaptureShellModule.Delegates.SetContextTellTarget>(address, OnTell);
        hook.Enable();
    }

    private bool OnTell(
        RaptureShellModule* shell,
        Utf8String* name,
        Utf8String* world,
        ushort worldId,
        ulong account,
        ulong content,
        ushort reason,
        bool stay
    )
    {
        var done = hook!.Original(shell, name, world, worldId, account, content, reason, stay);
        try
        {
            // Not while someone types in the game's own box, which does the same for "/tell Name@World".
            var atk = RaptureAtkModule.Instance();
            if (done && !stay && name != null && (atk == null || !((AtkModule*)atk)->IsTextInputActive()))
                Told(
                    name->ToString(),
                    Svc.Data.GetExcelSheet<World>().GetRowOrDefault(worldId)?.Name.ExtractText() is { Length: > 0 } known ? known
                        : world != null ? world->ToString()
                        : ""
                );
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Could not take over a tell");
        }

        return done;
    }

    public void Told(string name, string world)
    {
        if (name.Length > 0 && world.Length > 0 && plugin.TakesMenus)
            told = (new Target(Chan.Tell, 0, name, world), Settled);
    }

    private void OnRefresh(AddonEvent type, AddonArgs args)
    {
        // An exception must never travel back into the game.
        try
        {
            if (args is AddonRefreshArgs r && OnRefresh((AtkValue*)r.AtkValues, r.AtkValueCount))
                args.PreventOriginal();
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Could not take over the game's chat box");
        }
    }

    // True when the game's own box should stay closed.
    public bool OnRefresh(AtkValue* values, uint count)
    {
        if (values == null || count < 3 || values[0].Type is not (AtkValueType.Int or AtkValueType.UInt) || values[0].Int != Opens)
            return false;
        var text = values[2].Type is AtkValueType.String or AtkValueType.ConstString or AtkValueType.ManagedString
            ? values[2].GetValueAsString().Trim()
            : "";
        if (Wanted(text) is not { } wanted)
            return false;
        // Just opening the chat is for the keys setting. A menu has to work with the game's chat hidden as well.
        if (wanted.To is null ? !plugin.TakesInput : !plugin.TakesMenus)
        {
            Svc.Log.Information("Opening the chat was left to the game");
            return false;
        }

        waiting = wanted;
        return true;
    }

    private (Target? To, string Text)? Wanted(string text)
    {
        if (ReadCommand(text) is { } who)
            return (new Target(Chan.Tell, 0, who.Name, who.World), "");
        if (text.Length > 0)
            return text[0] == '/' ? (null, text) : null;
        if (Current() is not { } now)
            return null;
        // The game stays in the channel it was last in, which Murmur doesn't follow. The linkshell windows also open
        // the one it is already in.
        var chosen = now.Picked || (!now.Plain && ((now.Kind, now.Id) != before || IsLinkshell(now.Kind)));
        if (!chosen)
            return (null, "");
        return ToTarget(now) switch
        {
            { Chan: Chan.Tell, Name: "" } => (null, "/r "),
            { Chan: Chan.Tell, World: "" } => null,
            var to => (to, ""),
        };
    }

    private static bool IsLinkshell(int kind) => kind is (>= 9 and <= 16) or (>= 19 and <= 26);

    public static Target? ToTarget(Channel c) =>
        c.Kind switch
        {
            0 or 17 or 18 => new(Chan.Tell, 0, c.Name, c.World),
            1 => Target.Say,
            2 => new(Chan.Party),
            3 => new(Chan.Alliance),
            4 => new(Chan.Yell),
            5 => new(Chan.Shout),
            6 => new(Chan.FreeCompany),
            7 => new(Chan.PvpTeam),
            8 => new(Chan.Novice),
            >= 9 and <= 16 => new(Chan.CrossLinkshell, c.Kind - 8),
            >= 19 and <= 26 => new(Chan.Linkshell, c.Kind - 18),
            _ => null,
        };

    public static (string Name, string World)? ReadCommand(string text) =>
        Command().Match(text) is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) : null;

    [GeneratedRegex(@"^\s*/\w+ ([^@]+)@(\w+)\s*$")]
    private static partial Regex Command();

    private static Channel? ReadChannel()
    {
        var shell = RaptureShellModule.Instance();
        if (shell == null)
            return null;
        var input = UIInputData.Instance();
        var world = Svc.Data.GetExcelSheet<World>().GetRowOrDefault(shell->TellWorldId)?.Name.ExtractText() ?? "";
        return new Channel(
            shell->ChatType,
            shell->ContentId,
            shell->TellName.ToString(),
            world.Length > 0 ? world : shell->TellWorld.ToString(),
            shell->TempChatType != NoTempChannel,
            input != null && input->IsInputIdPressed(InputId.CMD_CHAT)
        );
    }

    // Not right away: the game is still in the middle of its menu.
    public void Update()
    {
        var shell = RaptureShellModule.Instance();
        if (shell != null)
            Remember(shell->ChatType, shell->ContentId);
        // The game's own menus open the box a moment later, which says more.
        if (waiting is not null)
            told = null;
        else if (told is { } t)
        {
            told = t with { Left = t.Left - 1 };
            if (t.Left <= 1)
                (waiting, told) = ((t.To, ""), null);
        }

        Open();
    }

    public void Remember(int kind, ulong id) => before = (kind, id);

    public void Open()
    {
        if (waiting is not { } now)
            return;
        waiting = null;
        if (now.To is not { Chan: Chan.Tell } to || !plugin.Window.TellFromHome(to))
        {
            if (now.To is { Chan: Chan.Tell, Conv: var conv })
                plugin.Window.Open(conv);
            plugin.Window.Focus(now.To, now.Text);
        }

        Svc.Log.Information("Took over the game's chat box for {Channel}", now.To?.Chan.ToString() ?? "typing");
    }

    public void Dispose()
    {
        Svc.Addons.UnregisterListener(AddonEvent.PreRefresh, "ChatLog", OnRefresh);
        hook?.Dispose();
    }
}
