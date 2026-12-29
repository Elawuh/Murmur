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
        if (found.TryGetValue(m.PluginTag, out var p) && (p is not null || DateTime.Now - read < Again))
            return p;
        if (DateTime.Now - read >= Again)
            Look();
        return found[m.PluginTag] = known.GetValueOrDefault(PluginTag.Key(m.PluginTag));
    }

    public string NameOf(string id)
    {
        if (known.Count == 0)
            Look();
        return known.Values.FirstOrDefault(p => p.Id == id)?.Name ?? id;
    }

    private void Look()
    {
        read = DateTime.Now;
        found.Clear();
        foreach (var p in Svc.Interface.InstalledPlugins)
        {
            var icon = known.Values.FirstOrDefault(k => k.Id == p.InternalName) ?? PluginIcons.Of(p);
            known.TryAdd(PluginTag.Key(p.Name), icon);
            known.TryAdd(PluginTag.Key(p.InternalName), icon);
        }
    }
}
