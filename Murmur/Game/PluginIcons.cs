using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Game.Command;
using Murmur.Text;

namespace Murmur.Game;

public static class PluginIcons
{
    private static readonly string[] Folders = ["images", "", "assets", "resources", "media", "res"];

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
            return new("Dalamud", "Dalamud", InFolder(Path.Combine(Svc.Interface.DalamudAssetDirectory.FullName, "UIRes"), ["logo.png"]));
        if (Svc.Interface.GetPlugin(owner) is not { } plugin)
            return null;
        var id = plugin.InternalName;
        string[] files = ["icon.png", $"{id}.png", $"{id}_icon.png", "icon-small.png"];
        var picture = InFolder(Path.GetDirectoryName(owner.Location), files)
            ?? InFolder(Path.Combine(Installed(), id, plugin.Version.ToString()), files);
        return new(id, plugin.Name, picture);
    }

    private static string? InFolder(string? folder, string[] files) =>
        string.IsNullOrEmpty(folder)
            ? null
            : files.SelectMany(file => Folders.Select(f => Path.Combine(folder, f, file))).FirstOrDefault(File.Exists);
}
