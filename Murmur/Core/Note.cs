namespace Murmur.Core;

// Written by hand, to be pinned. It is kept when it is unpinned.
[Serializable]
public sealed class Note
{
    public string Text = "";
    public bool Shown = true;
    public DateTime Made = DateTime.Now;

    public string Title => Text.Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "";
}
