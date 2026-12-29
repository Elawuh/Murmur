using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Game.Command;
using Dalamud.Plugin;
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
        return new(plugin.InternalName, plugin.Name, InFolder(Path.GetDirectoryName(owner.Location), Files(plugin)) ?? Kept(plugin));
    }

    public static PluginIcon Of(IExposedPlugin plugin) => new(plugin.InternalName, plugin.Name, Kept(plugin));

    private static string[] Files(IExposedPlugin p) =>
        ["icon.png", $"{p.InternalName}.png", $"{p.InternalName}_icon.png", "icon-small.png"];

    private static string? Kept(IExposedPlugin p) => InFolder(Path.Combine(Installed(), p.InternalName, p.Version.ToString()), Files(p));

    private static string? InFolder(string? folder, string[] files) =>
        string.IsNullOrEmpty(folder)
            ? null
            : files.SelectMany(file => Folders.Select(f => Path.Combine(folder, f, file))).FirstOrDefault(File.Exists);
}
