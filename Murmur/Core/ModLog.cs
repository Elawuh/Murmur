namespace Murmur.Core;

// Which modded animations and VFX were loaded, by the address of the character. Files load on other threads.
public sealed class ModLog
{
    private const int MostAnimations = 300;
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(5);
    private readonly Lock gate = new();
    private readonly Dictionary<nint, Seen> all = [];

    public void Loaded(nint address, string game, string file) => Loaded(address, game, file, DateTime.UtcNow);

    public void Loaded(nint address, string game, string file, DateTime now)
    {
        var animation = game.EndsWith(".pap", StringComparison.OrdinalIgnoreCase);
        if (address == 0 || (!animation && !game.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase)))
            return;
        var modded = ModCost.FileOnDisk(file) is not null;
        lock (gate)
        {
            if (!all.TryGetValue(address, out var seen))
            {
                if (!modded)
                    return;
                all[address] = seen = new Seen();
            }
            if (!animation)
            {
                if (modded)
                    seen.Vfx = now;
                return;
            }
            var path = game.ToLowerInvariant();
            if (!modded)
                seen.Animations.Remove(path);
            else if (seen.Animations.Count < MostAnimations || seen.Animations.ContainsKey(path))
                seen.Animations[path] = now;
        }
    }

    // Moves are the names of what the character is doing, such as "emote/dance01". The listed animations are those a sync plugin
    // put on them, which covers what was loaded before anyone listened.
    public (Heard? Animation, Heard? Vfx) Of(
        nint address,
        string who,
        Func<List<string>> moves,
        DateTime now,
        IReadOnlyCollection<string>? listed = null,
        bool glowing = false
    )
    {
        lock (gate)
        {
            if (!all.TryGetValue(address, out var seen))
                all[address] = seen = new Seen();
            if (seen.Who != who)
            {
                // The game gives the address of someone who left to the next person.
                if (seen.Who.Length > 0)
                    seen.Forget(seen.At);
                seen.Who = who;
            }
            seen.At = now;
            Heard? animation = null;
            var modded = seen.Animations.Keys.Concat(listed ?? []);
            if (modded.Any())
            {
                var ends = moves().Where(m => m.Length > 0).Select(m => "/" + m.ToLowerInvariant() + ".pap").ToList();
                var playing =
                    ends.Count > 0 && modded.Any(path => ends.Exists(end => path.EndsWith(end, StringComparison.OrdinalIgnoreCase)));
                if (playing)
                    seen.Moved = now;
                var last = seen.Animations.Values.Append(seen.Moved).Max();
                animation = last == default ? null : new Heard(last, playing);
            }
            if (glowing)
                seen.Vfx = now;
            return (animation, seen.Vfx == default ? null : new Heard(seen.Vfx, glowing));
        }
    }

    public void Prune(DateTime now)
    {
        lock (gate)
            foreach (var gone in all.Where(p => now - p.Value.Newest > Keep).Select(p => p.Key).ToList())
                all.Remove(gone);
    }

    public void Clear()
    {
        lock (gate)
            all.Clear();
    }

    private sealed class Seen
    {
        public readonly Dictionary<string, DateTime> Animations = [];
        public string Who = "";
        public DateTime At,
            Vfx,
            Moved;

        public DateTime Newest => Animations.Values.Append(At).Append(Vfx).Max();

        public void Forget(DateTime until)
        {
            foreach (var old in Animations.Where(a => a.Value <= until).Select(a => a.Key).ToList())
                Animations.Remove(old);
            if (Vfx <= until)
                Vfx = default;
            Moved = default;
        }
    }
}
