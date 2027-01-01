using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace Murmur.Core;

[Serializable]
public sealed partial class CustomCommand
{
    public const int LongestWait = 60;

    // What the game takes in one macro.
    public const int MostLines = 15,
        MostLetters = 180;

    // What is typed after the name goes here.
    public const string Typed = "<text>";

    public string Name = "";
    public string Text = "";

    // What menus and lists call it, and a word about it. It still runs by its name.
    public string Label = "";
    public string About = "";

    [JsonIgnore]
    public string Title =>
        Label.Trim() is { Length: > 0 } label ? label
        : Name.Length == 0 ? "No name yet"
        : Macro ? Name
        : "/" + Name;

    // Only in the list where they are made.
    public string Folder = "";

    // To be copied into the game, not run from here.
    public bool Macro;

    // Where it is in the game, whose macros those are unless they are the shared ones, and what was there last.
    public int Slot = -1;
    public bool Shared;
    public string Owner = "";
    public string Kept = "";

    // In the menu of names, where it targets them first.
    public bool OnNames;

    // Another name for one command, which gets what is typed after it.
    [JsonIgnore]
    public bool IsShortcut => Lines() is [['/', ..]];

    [JsonIgnore]
    public bool TakesText => IsShortcut || Text.Contains(Typed);

    public CustomCommand With(string typed)
    {
        var text =
            Text.Contains(Typed) ? Text.Replace(Typed, typed)
            : IsShortcut && typed.Length > 0 ? $"{Lines()[0]} {typed}"
            : Text;
        return new CustomCommand { Name = Name, Text = text };
    }

    public bool Waits() => Lines().Exists(l => Wait().IsMatch(l));

    public List<string> Lines() => Text.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    // On a line of its own, below the one the cursor is in. Gives back where the cursor goes.
    public int Put(string line, int caret)
    {
        caret = Math.Clamp(caret, 0, Text.Length);
        var from = caret == 0 ? 0 : Text.LastIndexOf('\n', caret - 1) + 1;
        var end = Text.IndexOf('\n', caret) is >= 0 and var i ? i : Text.Length;
        if (Text[from..end].Trim().Length == 0)
            Text = Text[..from] + line + Text[end..];
        else
        {
            Text = Text[..end] + "\n" + line + Text[end..];
            from = end + 1;
        }

        return from + line.Length;
    }

    [GeneratedRegex(@"^/wait\s+(?<n>\S+)|<wait\.(?<n>[^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex Wait();

    public static string Clean(string name) =>
        string.Concat(name.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_')).ToLowerInvariant();

    // Without a channel for its text: the game's own macros go wherever its chat is.
    public string? TooMuch(Target? t)
    {
        var lines = Lines();
        if (lines.Count == 0)
            return "It has no lines yet.";
        if (lines.Count > MostLines)
            return $"Too many lines: {lines.Count} of {MostLines}.";
        for (var i = 0; i < lines.Count; i++)
        {
            var line = Emoji.ToShortcodes(lines[i]);
            var letters = line.Length + (line.StartsWith('/') || t is null ? 0 : t.Prefix.Length);
            if (letters > MostLetters)
                return $"Line {i + 1} is too long: {letters} of {MostLetters}.";
            if (Wait().Matches(line).Any(m => !int.TryParse(m.Groups["n"].Value, out var n) || n is < 1 or > LongestWait))
                return $"Line {i + 1}: a wait is 1 to {LongestWait} whole seconds.";
        }

        return null;
    }
}
