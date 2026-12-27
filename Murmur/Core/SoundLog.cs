namespace Murmur.Core;

// The sync plugins forget a sound after half a minute or so, so the last one is kept here.
public sealed class SoundLog
{
    private static readonly TimeSpan Loading = TimeSpan.FromSeconds(1.5),
        Keep = TimeSpan.FromHours(1);
    private readonly Dictionary<string, Heard> last = [];
    private readonly Dictionary<string, DateTime> ended = [];

    public Heard? Note(string who, DateTime? at, bool playing, DateTime now)
    {
        Heard? known = last.TryGetValue(who, out var k) ? k : null;
        if (playing)
            known = new Heard(now, true);
        else if (at is { } t && (known is null || t > known.Value.Last))
            known = new Heard(t, false);
        else if (known is { } old)
            known = old with { Playing = false };
        if (known is not { } found || now - found.Last > Keep)
        {
            last.Remove(who);
            return null;
        }
        return last[who] = found;
    }

    // Others may play the same file, so once it has stopped it stays stopped until this person loads it again.
    public bool StillPlaying(string who, DateTime loaded, bool audible, DateTime now)
    {
        if (ended.GetValueOrDefault(who) == loaded)
            return false;
        if (audible || now - loaded < Loading)
            return true;
        ended[who] = loaded;
        return false;
    }

    public void Clear()
    {
        last.Clear();
        ended.Clear();
    }
}
