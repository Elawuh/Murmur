using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Murmur.Game;

public sealed unsafe class NativeChat : IDisposable
{
    private static readonly string[] Addons = ["ChatLog", "ChatLogPanel_0", "ChatLogPanel_1", "ChatLogPanel_2", "ChatLogPanel_3"];

    private bool hidden;
    private bool listening;

    public Action<bool> Set = SetVisible;

    public Func<bool> Hides = () => false;

    public void Update()
    {
        var hide = Hides();
        if (!hide && !hidden)
            return;
        // While the game has it hidden itself, it isn't ours to show.
        if (!hide && !GameUi.HasChat())
            return;
        if (!listening)
        {
            Svc.Addons.RegisterListener(AddonEvent.PreDraw, Addons, OnDraw);
            listening = true;
        }

        Set(!hide);
        hidden = hide;
    }

    // The game shows its chat again each time it brings its interface back, and would draw it once before the next update.
    private void OnDraw(AddonEvent type, AddonArgs args)
    {
        if (Hides())
            args.PreventOriginal();
    }

    private static void SetVisible(bool visible)
    {
        foreach (var name in Addons)
        {
            var a = Svc.GameGui.GetAddonByName<AtkUnitBase>(name);
            if (a != null && a->IsReady && a->IsVisible != visible)
                a->IsVisible = visible;
        }
    }

    public void Dispose()
    {
        if (listening)
            Svc.Addons.UnregisterListener(AddonEvent.PreDraw, Addons, OnDraw);
        listening = false;
        if (hidden)
            Set(true);
        hidden = false;
    }
}
