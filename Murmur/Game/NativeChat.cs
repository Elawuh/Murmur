using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Murmur.Game;

public sealed unsafe class NativeChat : IDisposable
{
    private static readonly string[] Addons = ["ChatLog", "ChatLogPanel_0", "ChatLogPanel_1", "ChatLogPanel_2", "ChatLogPanel_3"];

    private bool hidden;

    public Action<bool> Set = SetVisible;

    public void Update(bool hide)
    {
        if (!hide && !hidden)
            return;
        Set(!hide);
        hidden = hide;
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
        if (hidden)
            Set(true);
        hidden = false;
    }
}
