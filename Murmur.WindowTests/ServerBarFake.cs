using System.Numerics;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;

public sealed class ServerBarFake : IDtrBar
{
    public readonly List<Entry> All = [];

    public IReadOnlyList<IReadOnlyDtrBarEntry> Entries => All;

    public IDtrBarEntry Get(string title, SeString? text = null)
    {
        var made = new Entry(title) { Text = text };
        All.Add(made);
        return made;
    }

    public void Remove(string title) => All.RemoveAll(e => e.Title == title);

    public sealed class Entry(string title) : IDtrBarEntry
    {
        public string Title => title;
        public bool HasClickAction => OnClick is not null;
        public SeString? Text { get; set; }
        public SeString? Tooltip { get; set; }
        public bool Shown { get; set; } = true;
        public ushort MinimumWidth { get; set; }
        public bool UserHidden { get; set; }
        public Action<DtrInteractionEvent>? OnClick { get; set; }
        public (Vector2 Min, Vector2 Max) ScreenBounds => default;

        public void Remove() => Shown = false;

        public void Dispose() { }
    }
}
