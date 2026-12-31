namespace Murmur.Game;

// How far the chat was heard. It outlives Murmur itself, so that after a reload it is known what was missed.
public sealed class LastHeard
{
    private const string Place = "Murmur.LastHeard";

    // The log can start over at another login. Anything from longer before than this is not what was missed.
    private const int Slack = 5;

    private string character = "";
    private int from = -1,
        since;

    public LastHeard()
    {
        // Only plain types, as they come from another copy of Murmur.
        if (AppDomain.CurrentDomain.GetData(Place) is object[] was && was is [string who, int next, int time])
            (character, from, since) = (who, next, time);
        AppDomain.CurrentDomain.SetData(Place, null);
    }

    // Until it is known who is playing nothing is kept, so all from the first one on is still to be read.
    public void Unkept()
    {
        if (from < 0)
            (from, since) = (GameLog.Count(), GameLog.Now());
    }

    public void Leave(string who)
    {
        if (who.Length > 0)
            AppDomain.CurrentDomain.SetData(Place, new object[] { who, GameLog.Count(), GameLog.Now() });
    }

    public void Clear() => (character, from) = ("", -1);

    public List<GameLog.Line> Missed(string who)
    {
        var (first, time, mine) = (from, since, character.Length == 0 || character == who);
        Clear();
        return first < 0 || !mine ? [] : GameLog.From(first).Where(l => l.Time <= 0 || l.Time >= time - Slack).ToList();
    }
}
