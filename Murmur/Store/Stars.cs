using System.Text;

namespace Murmur.Store;

// Messages marked to keep, in a file of their own so that they stay when older chat is cleared.
public sealed class Stars(History history, Action<Exception, string> fail)
{
    private string character = "";
    private List<ChatMessage> all = [];
    private readonly HashSet<long> times = [];

    public int Count => all.Count;

    public void Open(string who)
    {
        character = who;
        all = character.Length > 0 ? history.Starred(character, new Filter()) : [];
        Know();
    }

    public bool Has(ChatMessage m) => times.Count > 0 && times.Contains(Second(m)) && all.Exists(s => Same(s, m));

    public void Set(IEnumerable<ChatMessage> which, bool on)
    {
        if (character.Length == 0)
            return;
        var next = all.Where(s => !which.Any(m => Same(s, m))).ToList();
        if (on)
            next.AddRange(which);
        next = [.. next.OrderBy(m => m.Time)];
        try
        {
            history.KeepStarred(character, next);
            all = next;
            Know();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            fail(e, "Could not save the starred messages");
        }
    }

    private void Know()
    {
        times.Clear();
        times.UnionWith(all.Select(Second));
    }

    private static long Second(ChatMessage m) => m.Time.Ticks / TimeSpan.TicksPerSecond;

    // The same one can be there as it arrived and as it was read back.
    private static bool Same(ChatMessage a, ChatMessage b) =>
        Second(a) == Second(b) && a.Type == b.Type && a.Name == b.Name && a.Text == b.Text;
}
