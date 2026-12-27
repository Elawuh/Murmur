namespace Murmur.Core;

public sealed class AutoFix(Func<string, string?> better)
{
    private (int Start, string Word, DateTime At)? waiting;
    private (string Text, int Start, int Caret, string Word)? done;
    private readonly HashSet<string> keep = new(StringComparer.OrdinalIgnoreCase);

    // Windows only knows which typos are obvious for some languages, so English has a short list of its own.
    private static readonly Dictionary<string, string> English = new(StringComparer.OrdinalIgnoreCase)
    {
        ["teh"] = "the",
        ["hte"] = "the",
        ["adn"] = "and",
        ["nad"] = "and",
        ["taht"] = "that",
        ["thta"] = "that",
        ["waht"] = "what",
        ["whta"] = "what",
        ["jsut"] = "just",
        ["knwo"] = "know",
        ["yuo"] = "you",
        ["abotu"] = "about",
        ["wiht"] = "with",
        ["recieve"] = "receive",
        ["recieved"] = "received",
        ["beleive"] = "believe",
        ["becuase"] = "because",
        ["becasue"] = "because",
        ["thier"] = "their",
        ["freind"] = "friend",
        ["freinds"] = "friends",
        ["wierd"] = "weird",
        ["alot"] = "a lot",
        ["definately"] = "definitely",
        ["seperate"] = "separate",
        ["occured"] = "occurred",
        ["tommorow"] = "tomorrow",
        ["tommorrow"] = "tomorrow",
        ["tomorow"] = "tomorrow",
        ["untill"] = "until",
        ["realy"] = "really",
        ["probaly"] = "probably",
        ["thnaks"] = "thanks",
        ["adress"] = "address",
        ["wich"] = "which",
        ["agian"] = "again",
        ["somthing"] = "something",
        ["peopel"] = "people",
        ["poeple"] = "people",
        ["dont"] = "don't",
        ["didnt"] = "didn't",
        ["doesnt"] = "doesn't",
        ["isnt"] = "isn't",
        ["wasnt"] = "wasn't",
        ["arent"] = "aren't",
        ["havent"] = "haven't",
        ["hasnt"] = "hasn't",
        ["couldnt"] = "couldn't",
        ["wouldnt"] = "wouldn't",
        ["shouldnt"] = "shouldn't",
        ["youre"] = "you're",
        ["theyre"] = "they're",
        ["thats"] = "that's",
    };

    public (string Text, int Caret)? Step(string before, string text, int caret, DateTime now)
    {
        if (text != before)
        {
            waiting = null;
            var was = done;
            done = null;
            if (was is { } d && before == d.Text && caret == d.Caret - 1 && text == d.Text.Remove(caret, 1))
            {
                keep.Add(d.Word);
                return ($"{d.Text[..d.Start]}{d.Word} {d.Text[d.Caret..]}", d.Start + d.Word.Length + 1);
            }

            if (
                text.Length == before.Length + 1
                && caret > 1
                && caret <= text.Length
                && text[caret - 1] == ' '
                && before == text.Remove(caret - 1, 1)
                && SpellText.Words(text).Find(w => w.End == caret - 1) is { Text.Length: > 0 } word
                && !keep.Contains(word.Text)
            )
                waiting = (word.Start, word.Text, now);
        }

        if (waiting is not { } w)
            return null;
        if (caret != w.Start + w.Word.Length + 1 || now - w.At > TimeSpan.FromSeconds(0.5))
        {
            waiting = null;
            return null;
        }
        if (better(w.Word) is not { } with)
            return null;
        waiting = null;
        if (with.Length == 0 || with == w.Word)
            return null;
        var made = $"{text[..w.Start]}{with}{text[(w.Start + w.Word.Length)..]}";
        var at = w.Start + with.Length + 1;
        done = (made, w.Start, at, w.Word);
        return (made, at);
    }

    public static string InEnglish(string word) =>
        !English.TryGetValue(word, out var with) ? ""
        : word.Length > 1 && word.All(char.IsUpper) ? with.ToUpperInvariant()
        : char.IsUpper(word[0]) ? char.ToUpperInvariant(with[0]) + with[1..]
        : with;
}
