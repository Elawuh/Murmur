using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Text;

namespace Murmur.Store;

public sealed class ChatMessage
{
    public required DateTime Time { get; init; }
    public required XivChatType Type { get; init; }
    public required string Conv { get; set; }
    public string Name { get; init; } = "";
    public string World { get; init; } = "";
    public bool Mine { get; init; }
    public required byte[] Body { get; init; }
    public required string Text { get; init; }
    public int[]? Rolls { get; init; }
    public bool Mention { get; init; }
    public byte Job { get; init; }

    // In the Novice Network, what the game put in front of the name: mentor, returner or new adventurer.
    public byte Standing { get; init; }
    public List<(string Text, byte Job)>? Fighters { get; init; }
    public bool Old { get; init; }

    public bool Quiet { get; init; }

    // Which one it was to arrive. The game's times only go down to the second.
    public int Number { get; set; }

    public uint EmoteAtMe { get; set; }

    // An emote that wasn't in the game's own chat.
    public bool Silent { get; init; }

    // On the report of a message that wasn't sent: what it said, until that has been put back in the text box.
    public (Target To, string Text)? Unsent { get; set; }

    // The name a plugin put in front of it, if that is what it looks like.
    public string PluginTag =>
        field ??=
            Name.Length == 0 && (Conv is Convs.Alerts or Convs.Log || Translation is not null) ? Murmur.Text.PluginTag.Read(Text) : "";

    // When it was put in the chat of what it translates. Nothing else has no sender there and starts like that.
    public Translation? Translation => Name.Length == 0 && !Convs.IsEvents(Conv) ? translation ??= Translation.Read(Text) : null;
    private Translation? translation;

    // What it translates, if that is known.
    public ChatMessage? Of { get; set; }

    // The other way around: its translation, once there is one.
    public ChatMessage? Translated { get; set; }

    // The text without what Babel put in front of it.
    public string Said => Translation is { } t ? t.Words(Text, Of) : Text;

    // Set when that plugin has a tab of its own.
    public string Own { get; set; } = "";

    public string Source => Sources.Of(Conv, Type);
    public string Kind => Own.Length > 0 ? Own : Core.Kind.Of(Source, Type);
    public bool IsEmote => Convs.IsEmote(Type);

    // The text of /em is only what someone does. The game leaves putting the name in front to the chat window.
    public bool IsOwnEmote => Name.Length > 0 && Type == XivChatType.CustomEmote;
    public bool IsNote => Conv == Convs.Note;
    public bool HasSender => Name.Length > 0 && !IsEmote && !Convs.IsEvents(Conv);
}
