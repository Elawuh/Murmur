using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Murmur.Core;

namespace Murmur.Game;

// "Send Tell" in the game's own menus and lists sets the tell target and then opens the game's chat box.
// The first part always runs untouched, because sent tells may pass through it as well. If the game's box
// then opens, it is closed again and Murmur opens on that person instead.
public sealed unsafe class TellCatcher : IDisposable
{
    private readonly Plugin plugin;
    private readonly Hook<RaptureShellModule.Delegates.SetContextTellTargetInForay>? hook;

    private (string Name, string World)? waiting;
    private bool taken;
    private DateTime until;

    public Func<bool> Typing = () => RaptureAtkModule.Instance() is var m && m != null && m->IsTextInputActive();
    public System.Action StopTyping = () =>
    {
        if (AtkStage.Instance() is var s && s != null)
            s->ClearFocus();
    };
    public Func<bool> InMacro = () => RaptureShellModule.Instance() is var s && s != null && s->MacroCurrentLine >= 0;

    public TellCatcher(Plugin plugin)
    {
        this.plugin = plugin;
        var address = (nint)RaptureShellModule.MemberFunctionPointers.SetContextTellTargetInForay;
        if (address == 0)
        {
            Svc.Log.Warning("\"Send Tell\" will open the game's own chat box: this game version isn't known yet");
            return;
        }

        hook = Svc.Hooks.HookFromAddress<RaptureShellModule.Delegates.SetContextTellTargetInForay>(address, OnTell);
        hook.Enable();
    }

    private void OnTell(
        RaptureShellModule* self,
        Utf8String* name,
        Utf8String* world,
        ushort worldId,
        ulong account,
        ulong content,
        ushort reason
    )
    {
        // An exception must never travel back into the game.
        try
        {
            if (name != null)
            {
                var w = Svc.Data.GetExcelSheet<World>().GetRowOrDefault(worldId)?.Name.ExtractText() ?? "";
                Caught(
                    name->ToString(),
                    w.Length > 0 ? w
                        : world == null ? ""
                        : world->ToString()
                );
            }
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Could not take over a tell");
        }
        hook!.Original(self, name, world, worldId, account, content, reason);
    }

    public void Caught(string name, string world)
    {
        if (name.Length == 0 || world.Length == 0 || !plugin.TakesInput || InMacro() || Typing())
            return;
        if (DateTime.Now - plugin.Outbox.LastSent < TimeSpan.FromSeconds(0.5))
            return;
        (waiting, taken, until) = ((name, world), false, DateTime.Now.AddSeconds(0.4));
    }

    public void Update()
    {
        if (waiting is not { } who)
            return;
        if (Typing())
        {
            StopTyping();
            if (!taken)
                Take(who);
        }

        if (DateTime.Now < until)
            return;
        waiting = null;
        if (!taken && plugin.Config.HideNative)
            Take(who);
    }

    private void Take((string Name, string World) who)
    {
        taken = true;
        var target = new Target(Chan.Tell, 0, who.Name, who.World);
        plugin.Window.Open(target.Conv);
        plugin.Window.Focus(target, "");
        Svc.Log.Debug("Took over \"Send Tell\"");
    }

    public void Dispose() => hook?.Dispose();
}
