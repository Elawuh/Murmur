namespace Murmur.Core;

// Undo for the typing boxes. ImGui has its own, but it knows nothing of text changed from outside, such as
// a sent message or a picked suggestion, and could then step outside the text.
public sealed class UndoLog
{
    private readonly List<(string Text, int Caret)> states = [("", 0)];
    private int at;
    private DateTime last;

    public void Note(string text, int caret, DateTime now)
    {
        var before = states[at].Text;
        if (text == before)
            return;
        states.RemoveRange(at + 1, states.Count - at - 1);
        var typing = at > 0 && now - last < TimeSpan.FromSeconds(1) && text.Length == before.Length + 1 && text[^1] != ' ';
        last = now;
        if (typing)
        {
            states[at] = (text, caret);
            return;
        }
        states.Add((text, caret));
        if (states.Count > 100)
            states.RemoveAt(0);
        at = states.Count - 1;
    }

    public (string Text, int Caret)? Step(int dir)
    {
        if (at + dir < 0 || at + dir >= states.Count)
            return null;
        at += dir;
        last = default;
        return states[at];
    }

    public void Clear(string text)
    {
        states.Clear();
        states.Add((text, text.Length));
        at = 0;
        last = default;
    }
}
