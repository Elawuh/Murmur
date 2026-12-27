using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Game.Command;
using Murmur.Text;

namespace Murmur.Game;

public static class PluginIcons
{
    private static readonly string[] Folders = ["images", "", "assets", "resources", "media"];

    // Weak, so a plugin that is turned off can still unload.
    private static readonly ConditionalWeakTable<Assembly, PluginIcon> found = [];

    public static Func<string> Installed = () =>
        Path.GetFullPath(Path.Combine(Svc.Interface.GetPluginConfigDirectory(), "..", "..", "installedPlugins"));

    public static PluginIcon? Of(IReadOnlyCommandInfo command)
    {
        var owner = command.Handler.Method.Module.Assembly;
        if (found.TryGetValue(owner, out var icon))
            return icon;
        icon = Find(owner);
        if (icon is not null)
            found.AddOrUpdate(owner, icon);
        return icon;
    }

    private static PluginIcon? Find(Assembly owner)
    {
        if (owner == typeof(IReadOnlyCommandInfo).Assembly)
            return new("Dalamud", InFolder(Path.Combine(Svc.Interface.DalamudAssetDirectory.FullName, "UIRes"), "logo.png"));
        if (Svc.Interface.GetPlugin(owner) is not { } plugin)
            return null;
        var picture = InFolder(Path.GetDirectoryName(owner.Location), "icon.png")
            ?? InFolder(Path.Combine(Installed(), plugin.InternalName, plugin.Version.ToString()), "icon.png");
        return new(plugin.Name, picture);
    }

    private static string? InFolder(string? folder, string file) =>
        string.IsNullOrEmpty(folder) ? null : Folders.Select(f => Path.Combine(folder, f, file)).FirstOrDefault(File.Exists);
}
