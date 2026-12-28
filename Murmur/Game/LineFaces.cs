using Murmur.Text;

namespace Murmur.Game;

// The icon of what a line does: of its emote, or of the plugin whose command it is.
public sealed class LineFaces(Plugin plugin)
{
    public readonly record struct Face(string Name, uint Icon, PluginIcon? From);

    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(10);
    private readonly Dictionary<string, (Face Face, DateTime At)> known = [];

    public Face Of(string line)
    {
        var now = DateTime.UtcNow;
        if (known.TryGetValue(line, out var had) && now - had.At < Fresh)
            return had.Face;
        // Going through all the emotes takes a while the first time, so that is done beforehand.
        if (!plugin.Actions.Ready)
            return default;
        if (known.Count > 200)
            known.Clear();
        var face = Look(line);
        if (!Abilities.Looking)
            known[line] = (face, now);
        return face;
    }

    private Face Look(string line)
    {
        var does = plugin.Commands.Find(line) is { } c ? c.Lines().FirstOrDefault("") : line;
        if (!does.StartsWith('/'))
            return default;
        if (plugin.Actions.EmoteOf(does) is { } emote)
            return new Face(does == line ? emote.Name : "", emote.Icon, null);
        if (Abilities.IconOf(does) is > 0 and var ability)
            return new Face(does == line ? Abilities.About(does)?.Name ?? "" : "", ability, null);
        var word = does.Split(' ')[0];
        return new Face("", 0, Svc.Commands.Commands.TryGetValue(word, out var command) ? PluginIcons.Of(command) : null);
    }
}
