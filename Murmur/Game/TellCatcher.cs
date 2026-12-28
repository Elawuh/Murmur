using System.Text.RegularExpressions;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Murmur.Core;

namespace Murmur.Game;

// "Send Tell" in the game's menus and lists opens the game's chat box. Some of them pick the person first, others
// write "/tell Name@World" into the box, but all of them tell the chat window about it in the same way.
public sealed unsafe partial class TellCatcher : IDisposable
{
    // What the chat window is told first when it opens for a tell.
    private const int ForTell = 5;
    private const int NoTempChannel = -2;

    private readonly Plugin plugin;
    private (string Name, string World)? waiting;

    public Func<(string Name, string World)?> Picked = ReadPicked;

    public TellCatcher(Plugin plugin)
    {
        this.plugin = plugin;
        Svc.Addons.RegisterListener(AddonEvent.PreRefresh, "ChatLog", OnRefresh);
    }

    private void OnRefresh(AddonEvent type, AddonArgs args)
    {
        if (args is AddonRefreshArgs r && OnRefresh((AtkValue*)r.AtkValues, r.AtkValueCount))
            args.PreventOriginal();
    }

    // True when the game's own box should stay closed.
    public bool OnRefresh(AtkValue* values, uint count)
    {
        if (values == null || count < 3 || values[0].Type is not (AtkValueType.Int or AtkValueType.UInt) || values[0].Int != ForTell)
            return false;
        var text = values[2].GetValueAsString();
        if ((text.Trim().Length == 0 ? Picked() : ReadCommand(text)) is not { Name.Length: > 0, World.Length: > 0 } who)
            return false;
        if (!plugin.TakesTells)
        {
            Svc.Log.Information("\"Send Tell\" was left to the game's own chat");
            return false;
        }

        waiting = who;
        return true;
    }

    public static (string Name, string World)? ReadCommand(string text) =>
        Command().Match(text) is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) : null;

    [GeneratedRegex(@"^\s*/\w+ ([^@]+)@(\w+)\s*$")]
    private static partial Regex Command();

    private static (string Name, string World)? ReadPicked()
    {
        var shell = RaptureShellModule.Instance();
        if (shell == null || shell->TempChatType == NoTempChannel)
            return null;
        var world = Svc.Data.GetExcelSheet<World>().GetRowOrDefault(shell->TellWorldId)?.Name.ExtractText() ?? "";
        return (shell->TellName.ToString(), world.Length > 0 ? world : shell->TellWorld.ToString());
    }

    // Not right away: the game is still in the middle of its menu.
    public void Update()
    {
        if (waiting is not { } who)
            return;
        waiting = null;
        var target = new Target(Chan.Tell, 0, who.Name, who.World);
        plugin.Window.Open(target.Conv);
        plugin.Window.Focus(target, "");
        Svc.Log.Information("Took over \"Send Tell\"");
    }

    public void Dispose() => Svc.Addons.UnregisterListener(AddonEvent.PreRefresh, "ChatLog", OnRefresh);
}
