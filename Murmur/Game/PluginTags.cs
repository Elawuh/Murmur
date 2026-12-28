using Dalamud.Plugin;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.Game;

// Which plugin wrote a message, going by the name in front of it.
public sealed class PluginTags
{
    private static readonly TimeSpan Again = TimeSpan.FromSeconds(30);
    private readonly Dictionary<string, PluginIcon> known = [];
    private readonly Dictionary<string, PluginIcon?> found = [];
    private DateTime read;

    public PluginIcon? Of(ChatMessage m)
    {
        if (m.PluginTag.Length == 0)
            return null;
        if (found.TryGetValue(m.PluginTag, out var p) && (p is not null || DateTime.UtcNow - read < Again))
            return p;
        if (DateTime.UtcNow - read >= Again)
            Look();
        return found[m.PluginTag] = known.GetValueOrDefault(PluginTag.Key(m.PluginTag));
    }

    public string NameOf(string id)
    {
        if (known.Count == 0)
            Look();
        return known.Values.FirstOrDefault(p => p.Id == id)?.Name ?? id;
    }

    // Everyone who wrote something lately.
    public List<PluginIcon> In(IEnumerable<ChatMessage> messages) =>
        messages.Where(m => m.PluginTag.Length > 0).Select(Of).OfType<PluginIcon>().DistinctBy(p => p.Id).OrderBy(p => p.Name).ToList();

    private static IExposedPlugin? Loaded(string id) =>
        Svc.Interface.InstalledPlugins.FirstOrDefault(p => p.InternalName == id && p.IsLoaded);

    // Its settings, or its main window if it has no settings.
    public static bool CanOpen(string id) => Loaded(id) is { } p && (p.HasConfigUi || p.HasMainUi);

    public static void Open(string id)
    {
        try
        {
            if (Loaded(id) is not { } p)
                return;
            if (p.HasConfigUi)
                p.OpenConfigUi();
            else if (p.HasMainUi)
                p.OpenMainUi();
        }
        catch (Exception e)
        {
            Svc.Log.Warning(e, "{Plugin} did not open", id);
        }
    }

    private void Look()
    {
        read = DateTime.UtcNow;
        found.Clear();
        foreach (var p in Svc.Interface.InstalledPlugins)
        {
            var icon = known.Values.FirstOrDefault(k => k.Id == p.InternalName) ?? PluginIcons.Of(p);
            known.TryAdd(PluginTag.Key(p.Name), icon);
            known.TryAdd(PluginTag.Key(p.InternalName), icon);
        }
    }
}
