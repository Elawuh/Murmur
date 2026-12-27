using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;

namespace Murmur.Game;

public sealed unsafe class LinkCatcher : IDisposable
{
    private readonly Plugin plugin;
    private readonly Hook<AgentChatLog.Delegates.InsertTextCommandParam>? hook;
    private static bool ours;

    public LinkCatcher(Plugin plugin)
    {
        this.plugin = plugin;
        var address = (nint)AgentChatLog.MemberFunctionPointers.InsertTextCommandParam;
        if (address == 0)
        {
            Svc.Log.Warning("Links from the game's menus will go to its own chat box: this game version isn't known yet");
            return;
        }

        hook = Svc.Hooks.HookFromAddress<AgentChatLog.Delegates.InsertTextCommandParam>(address, OnInsert);
        hook.Enable();
    }

    public static void Quietly(System.Action link)
    {
        ours = true;
        try
        {
            link();
        }
        finally
        {
            ours = false;
        }
    }

    private bool OnInsert(AgentChatLog* self, uint id, bool unknown)
    {
        // An exception must never travel back into the game.
        try
        {
            if (plugin.TakesInput)
            {
                if (ours)
                    return true;
                if (Placeholder(id) is { } text)
                {
                    Svc.Framework.RunOnTick(() => plugin.Box.AddLink(text));
                    return true;
                }
            }
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Could not take over a link");
        }
        return hook!.Original(self, id, unknown);
    }

    public static string? Placeholder(uint id) =>
        Svc.Data.GetExcelSheet<TextCommandParam>().GetRowOrDefault(id)?.Param.ExtractText() is ['<', .., '>'] s ? s : null;

    public void Dispose() => hook?.Dispose();
}
