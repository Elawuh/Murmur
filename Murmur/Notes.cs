using Dalamud.Game.Text;
using Lumina.Text;
using Murmur.Core;
using Murmur.Store;

namespace Murmur;

// Your own notes, which are among the pinned messages.
public sealed class Notes
{
    private readonly Plugin plugin;
    private readonly List<(Note Note, ChatMessage Message)> pinned = [];

    public Notes(Plugin plugin)
    {
        this.plugin = plugin;
        All.RemoveAll(n => n is not { Text.Length: > 0 });
        Pin();
    }

    public List<Note> All => plugin.Config.Notes;

    public Note? Of(ChatMessage m) => pinned.Find(p => p.Message == m).Note;

    public Note? Add(string text)
    {
        if (text.Trim().Length == 0)
            return null;
        var note = new Note { Text = text.Trim(), Shown = false };
        All.Add(note);
        Show(note, true);
        return note;
    }

    public void Change(Note note, string text)
    {
        if (text.Trim().Length == 0)
            return;
        note.Text = text.Trim();
        Changed();
    }

    public void Show(Note note, bool on)
    {
        if (note.Shown == on)
            return;
        var first = plugin.Store.Get(Convs.Pinned).Count == 0;
        note.Shown = on;
        Changed();
        if (on)
            plugin.Window.ShowPins(first);
        else if (plugin.Store.Get(Convs.Pinned).Count == 0)
            plugin.Window.UnpinAll();
    }

    public void HideAll()
    {
        if (!All.Exists(n => n.Shown))
            return;
        All.ForEach(n => n.Shown = false);
        Changed();
    }

    public void Remove(Note note)
    {
        Show(note, false);
        All.Remove(note);
        plugin.SaveQuietly();
    }

    private void Changed()
    {
        Pin();
        plugin.SaveQuietly();
    }

    private void Pin()
    {
        pinned.Clear();
        pinned.AddRange(All.Where(n => n.Shown).Select(n => (n, Message(n))));
        plugin.Store.PinNotes(pinned.Select(p => p.Message));
    }

    private static ChatMessage Message(Note note)
    {
        var sb = new SeStringBuilder();
        var lines = note.Text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
            (i > 0 ? sb.AppendNewLine() : sb).Append(lines[i].TrimEnd());
        return new ChatMessage
        {
            Time = note.Made,
            Type = XivChatType.None,
            Conv = Convs.Note,
            Body = sb.ToArray(),
            Text = note.Text,
        };
    }
}
