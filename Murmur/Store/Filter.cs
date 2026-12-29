using System.Text.RegularExpressions;
using Dalamud.Game.Text;
using Murmur.Core;

namespace Murmur.Store;

// What to look for in the saved chat. Good for a line, and for what the index knows about a whole day.
public sealed record Filter
{
    public IReadOnlyCollection<string>? Convs { get; init; }
    public Func<string, XivChatType, bool>? Kinds { get; init; }
    public LogReader.Person? Who
    {
        get;
        init => (field, Tell) = (value, value is { Me: false } p ? Core.Convs.Tell(p.Name, p.World) : "");
    }

    // The conversation with them, where what you said counts as well.
    public string Tell { get; private init; } = "";
    public string Words { get; init; } = "";

    // Instead of the words.
    public Regex? Pattern { get; init; }

    // What has to be in a message for it to match.
    public IReadOnlyList<string> Sure => Pattern is null ? [Words] : Core.Pattern.Sure(Pattern.ToString());
    public bool Mentions { get; init; }
    public Period When { get; init; }

    public bool Has(string conv, XivChatType type) => (Convs is null || Convs.Contains(conv)) && (Kinds is null || Kinds(conv, type));

    public bool Has(SavedLine l) =>
        Has(l.Conv, l.Type)
        && When.HasTime(l.Time)
        && (!Mentions || (l.Mention && !Core.Convs.IsTell(l.Conv)))
        && Is(l.Conv, l.Name, l.World, l.Mine)
        && (
            Pattern is { } p
                ? p.IsMatch(l.Name) || p.IsMatch(l.Text)
                : Words.Length == 0
                    || l.Name.Contains(Words, StringComparison.OrdinalIgnoreCase)
                    || l.Text.Contains(Words, StringComparison.OrdinalIgnoreCase)
        );

    private bool Is(string conv, string name, string world, bool mine) =>
        Who is not { } p || (p.Me ? mine : (!mine && name == p.Name && world == p.World) || conv == Tell);
}
