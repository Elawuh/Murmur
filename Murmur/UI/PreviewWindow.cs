using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Murmur.Core;
using Murmur.Store;

namespace Murmur.UI;

public sealed class PreviewWindow : Window
{
    private const double FadeIn = 0.15,
        FadeOut = 0.8;
    private const int MaxWaiting = 20;

    private readonly Plugin plugin;
    private readonly List<Note> notes = [],
        spoken = [];
    private DateTime lastDraw;
    public Func<DateTime> Now = () => DateTime.UtcNow;
    private IDisposable? style;
    private readonly List<Call> calls = [];

    public static float Tall => UI.Draw.Px(27);

    public int Up => notes.Count(n => n.Up);

    public int Waiting => notes.Count(n => !n.Up && !Held(n));

    // What a minimised popout says next to its button, oldest first.
    public List<Note> Spoken(string dock) => spoken.FindAll(n => n.Dock == dock && (n.Shown > 0 || !Held(n)));

    // Until a fight or cutscene is over. What was already there runs out as usual.
    private bool Held(Note n) => plugin.Config.CalmPreviews && (plugin.Config.CalmTells || !n.Tell) && plugin.Busy();

    public PreviewWindow(Plugin plugin)
        : base(
            "###MurmurPreviews",
            ImGuiWindowFlags.NoDecoration
                | ImGuiWindowFlags.NoBackground
                | ImGuiWindowFlags.AlwaysAutoResize
                | ImGuiWindowFlags.NoMove
                | ImGuiWindowFlags.NoFocusOnAppearing
                | ImGuiWindowFlags.NoNav
                | ImGuiWindowFlags.NoSavedSettings
                | ImGuiWindowFlags.NoDocking
        )
    {
        this.plugin = plugin;
        IsOpen = true;
        RespectCloseHotkey = false;
        DisableWindowSounds = true;
        ShowCloseButton = false;
    }

    public void OnReceived(ChatMessage m)
    {
        // Time to read it again.
        if (m.Of is { } of && notes.Concat(spoken).FirstOrDefault(n => n.Message == of) is { } known)
            known.Left = Math.Max(known.Left, plugin.Config.PreviewSeconds);
        var talk = !Convs.IsTell(m.Conv) && !m.Mention;
        var small = plugin.Panels.Minimised(m.Conv);
        if (m.Mine || m.Quiet || (plugin.HidesTells && Convs.IsTell(m.Conv)) || m.Conv is Convs.Log or Convs.Battle)
            return;
        if (plugin.Config.SpeechBubbles && plugin.Panels.SmallWith(m) is { } dock)
        {
            Speak(dock, m);
            return;
        }
        if (
            !plugin.Config.Previews
            || (plugin.TellWindow && Convs.IsTell(m.Conv) && !small)
            || plugin.Window.Shows(m)
            || plugin.IsPopped(m)
            || (talk && (small || plugin.Window.Tucked || (Sources.AtFirst.Contains(m.Source) && !plugin.Store.InHome(m.Kind))))
        )
            return;
        if (notes.Find(n => n.Message.Conv == m.Conv) is { } same)
        {
            (same.Message, same.Added, same.Left) = (m, Now(), plugin.Config.PreviewSeconds);
            same.More++;
            if (Held(same))
                same.Up = false;
            if (same.Tell)
            {
                notes.Remove(same);
                notes.Add(same);
            }
            return;
        }

        notes.Add(new Note { Message = m, Added = Now() });
        if (notes.Count(n => !n.Up) > MaxWaiting)
            notes.Remove(notes.FirstOrDefault(n => !n.Up && !n.Tell) ?? notes.First(n => !n.Up));
    }

    private void Speak(string dock, ChatMessage m)
    {
        if (plugin.IsPopped(m) || (!plugin.Window.Tucked && plugin.Window.View == m.Conv))
            return;
        var had = spoken.Find(n => n.Dock == dock && n.Message.Conv == m.Conv);
        spoken.RemoveAll(n => n == had);
        var note = new Note
        {
            Message = m,
            Added = Now(),
            Dock = dock,
            Left = plugin.Config.PreviewSeconds,
            More = had is null ? 0 : had.More + 1,
        };
        note.Shown = had is null || Held(note) ? 0 : had.Shown;
        spoken.Add(note);
        if (spoken.FindAll(n => n.Dock == dock) is var all && all.Count > Math.Clamp(plugin.Config.PreviewMax, 1, 8))
            spoken.Remove(all[0]);
    }

    public void Ring(string id, FontAwesomeIcon icon, Func<string> text, double seconds, System.Action? open = null)
    {
        var call = new Call(id, icon, text, seconds, Now(), open);
        var at = calls.FindIndex(c => c.Id == id);
        if (at < 0)
            calls.Add(call);
        else
            calls[at] = call;
    }

    public void Silence(string id) => calls.RemoveAll(c => c.Id == id);

    public bool Rings(string id) => calls.Exists(c => c.Id == id);

    private void DrawCall(Call c, float h, float x)
    {
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var left = c.Seconds - (Now() - c.Since).TotalSeconds;
        var time = $"{Math.Max(0, (int)Math.Ceiling(left))}";
        var ts = UI.Draw.Size(time, true);
        var text = UI.Draw.Fit(c.Text(), plugin.Window.Width - UI.Draw.Px(50) - ts.X - x);
        var w = UI.Draw.Px(37) + UI.Draw.Size(text).X + ts.X;
        var at = ImGui.GetCursorScreenPos();
        var close = ImGui.InvisibleButton("call" + c.Id, new Vector2(w + x, h));
        var hover = ImGui.IsItemHovered();
        dl.AddRectFilled(at, at + new Vector2(w + x, h), hover ? Theme.Mix(t.Accent, t.On, 0.12f) : t.Accent, h / 2);
        UI.Draw.Icon(c.Icon, at + new Vector2(UI.Draw.Px(15), h / 2), t.On, UI.Draw.Px(12));
        UI.Draw.Text(at + new Vector2(UI.Draw.Px(27), (h - ImGui.GetTextLineHeight()) / 2), t.On, text);
        UI.Draw.Text(at + new Vector2(w - ts.X, (h - ts.Y) / 2), Theme.Alpha(t.On, 0.75f), time, true);
        UI.Draw.Icon(
            FontAwesomeIcon.Times,
            at + new Vector2(w + (x / 2) + UI.Draw.Px(3), h / 2),
            Theme.Alpha(t.On, hover ? 1 : 0.7f),
            UI.Draw.Px(11)
        );
        if (!close)
            return;
        calls.Remove(c);
        if (ImGui.GetMousePos().X < at.X + w)
            c.Open?.Invoke();
    }

    private void Forget(Predicate<Note> which)
    {
        notes.RemoveAll(which);
        spoken.RemoveAll(which);
    }

    public void DropTells() => Forget(n => n.Tell);

    public void Drop(Func<ChatMessage, bool> which) => Forget(n => which(n.Message));

    public void Drop(string dock) => spoken.RemoveAll(n => n.Dock == dock && n.Left <= 0);

    public void Silent(string dock) => spoken.RemoveAll(n => n.Dock == dock);

    public void Seen(string conv) =>
        Forget(n =>
            plugin.Store.Covers(conv, n.Message.Conv, n.Message.Kind) || (conv == Convs.Mentions && MessageStore.IsMention(n.Message))
        );

    public override bool DrawConditions()
    {
        foreach (var n in notes.Where(n => !n.Up && Held(n)))
            n.Added = Now();
        notes.RemoveAll(n => !n.Up && Now() - n.Added > TimeSpan.FromMinutes(5));
        calls.RemoveAll(c => (Now() - c.Since).TotalSeconds >= c.Seconds);
        if (!plugin.Config.Previews)
            notes.Clear();
        return Up + Waiting + calls.Count > 0 && plugin.Config.Shown && ChatWindow.GameReady && plugin.Window.Width > 0;
    }

    public override void PreDraw()
    {
        var above = plugin.Window.Tucked ? plugin.Bubble.At : plugin.Window.At - new Vector2(0, plugin.Panels.Beside(DockSide.Above));
        ImGui.SetNextWindowPos(above - new Vector2(0, UI.Draw.Px(6) + plugin.CatchUpWindow.Above), ImGuiCond.Always, new Vector2(0, 1));
        style = new ChatWindow.Stack2(
            plugin.Theme.Push(UI.Draw.Scale),
            ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, Vector2.Zero).Push(ImGuiStyleVar.WindowMinSize, Vector2.One)
        );
    }

    public override void PostDraw()
    {
        style?.Dispose();
        style = null;
    }

    public override void Draw()
    {
        using var _ = plugin.Cost.Of(Part.Pills);
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var (h, x) = (Tall, UI.Draw.Px(24));
        using var gap = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0, UI.Draw.Px(4)));
        var now = Now();
        var since = now - lastDraw is var d && d > TimeSpan.Zero && d < TimeSpan.FromSeconds(0.5) ? d.TotalSeconds : 0;
        lastDraw = now;
        notes.RemoveAll(n => n.Up && n.Left <= 0);
        FillPlaces();
        foreach (var c in calls.ToArray())
            DrawCall(c, h, x);
        foreach (var note in notes.Where(n => n.Up && n.Tell).Reverse().Concat(notes.Where(n => n.Up && !n.Tell)).ToArray())
            DrawNote(note, plugin.Window.Width, since);

        if (Waiting > 0)
            DrawWaiting(h, x);
    }

    // With a tip it is a speech bubble that points there. Returns how wide it is.
    public float DrawNote(Note note, float most, double since, float? right = null, Vector2? tip = null)
    {
        var (t, dl, h, x) = (plugin.Theme, ImGui.GetWindowDrawList(), Tall, UI.Draw.Px(24));
        var m = note.Message;
        note.Shown += since;
        note.Left -= since;
        var alpha = (float)Math.Clamp(Math.Min(note.Shown / FadeIn, note.Left / FadeOut), 0, 1);
        alpha = alpha * alpha * (3 - (2 * alpha));
        var who = m.HasSender || m.IsOwnEmote ? Names.Mask.FirstName(m.Name) : "";
        var c = t.Colour(m.Conv, m.Type);
        var ww = who.Length > 0 ? UI.Draw.Size(who).X + UI.Draw.Px(6) : 0;
        var more = note.More > 0 ? $"+{note.More}" : "";
        var ms = UI.Draw.Size(more, true);
        var mw = more.Length > 0 ? ms.X + UI.Draw.Px(6) : 0;
        // There is only room for one of them.
        var words = m.Translated ?? m;
        if (words != m)
            ww += UI.Draw.Px(18);
        plugin.NeedLetters(words.Text);
        var text = UI.Draw.FitMessage(StreamView.TextOf(words), most - UI.Draw.Px(26) - ww - mw - x);
        var tw = UI.Draw.Size(text).X;
        var w = UI.Draw.Px(26) + ww + tw + mw;
        var at = ImGui.GetCursorScreenPos();
        if (right is { } end)
            ImGui.SetCursorScreenPos(at = new Vector2(MathF.Round(end - w - x), at.Y));
        ImGui.PushID(m.Conv);
        if (ImGui.InvisibleButton("open", new Vector2(w, h)))
            plugin.Window.Answer(plugin.PlaceOf(m));

        var hover = ImGui.IsItemHovered();
        ImGui.SameLine(0, 0);
        var close = ImGui.InvisibleButton("close", new Vector2(x, h));
        var hoverClose = ImGui.IsItemHovered();
        ImGui.PopID();
        if (hover || hoverClose)
        {
            note.Left = Math.Max(note.Left + since, FadeOut);
        }
        if (hover && words != m)
            UI.Draw.Tip(StreamView.TextOf(m));

        var back = Theme.Alpha(hover ? t.Raise : t.Bg, 0.92f * alpha);
        dl.AddRectFilled(at, at + new Vector2(w + x, h), back, h / 2);
        if (tip is { } to)
        {
            // Up to where the round end is, so that they don't overlap.
            var half = UI.Draw.Px(6);
            var edge = (h / 2) - MathF.Sqrt((h * h / 4) - (half * half));
            var from = to.X < at.X ? at.X + edge : at.X + w + x - edge;
            dl.AddTriangleFilled(to, new Vector2(from, to.Y - half), new Vector2(from, to.Y + half), back);
        }
        dl.AddCircleFilled(at + new Vector2(UI.Draw.Px(14), h / 2), UI.Draw.Px(4), Theme.Alpha(c, alpha));
        var span = (float)(Math.Clamp(note.Left / Math.Max(1, plugin.Config.PreviewSeconds), 0, 1) * (w + x - h));
        var foot = MathF.Round(at.Y + h - UI.Draw.Px(3));
        if (span >= 1)
            dl.AddRectFilled(
                new Vector2(at.X + (h / 2), foot),
                new Vector2(at.X + (h / 2) + span, foot + Math.Max(1, MathF.Round(UI.Draw.Px(1.5f)))),
                Theme.Alpha(c, 0.75f * alpha)
            );
        var y = UI.Draw.Top(at.Y + (h / 2));
        if (who.Length > 0)
            NameArt.Text(new Vector2(at.X + UI.Draw.Px(24), y), t.NamePaint(m.Name, c, null, m.Job), who, alpha);
        if (words != m)
            UI.Draw.Icon(
                FontAwesomeIcon.Language,
                new Vector2(at.X + UI.Draw.Px(12.5f) + ww, at.Y + (h / 2)),
                Theme.Alpha(t.Dim, alpha),
                UI.Draw.Px(11)
            );
        UI.Draw.Text(new Vector2(at.X + UI.Draw.Px(24) + ww, y), Theme.Alpha(t.Ink, alpha), text);
        if (more.Length > 0)
            UI.Draw.Text(
                new Vector2(at.X + UI.Draw.Px(30) + ww + tw, UI.Draw.Top(at.Y + (h / 2), true)),
                Theme.Alpha(t.Dim, alpha),
                more,
                true
            );
        UI.Draw.Icon(
            FontAwesomeIcon.Times,
            at + new Vector2(w + (x / 2) - UI.Draw.Px(2), h / 2),
            Theme.Alpha(hoverClose ? t.Ink : t.Dim, alpha),
            UI.Draw.Px(11)
        );
        if (close)
            Forget(n => n == note);
        return w + x;
    }

    private void FillPlaces()
    {
        var most = Math.Clamp(plugin.Config.PreviewMax, 1, 8);
        var tells = notes.Count(n => n.Tell && !n.Up && !Held(n));
        while (tells > 0 && Up >= most && notes.FindLast(n => n.Up && !n.Tell) is { } back)
        {
            back.Up = false;
            tells--;
        }
        while (Up > most)
            (notes.FindLast(n => n.Up && !n.Tell) ?? notes.FindLast(n => n.Up))!.Up = false;
        foreach (var next in notes.Where(n => !n.Up && !Held(n)).OrderByDescending(n => n.Tell).Take(most - Up).ToList())
        {
            next.Up = true;
            next.Shown = 0;
            next.Left = next.Left > 0 ? Math.Max(next.Left, 3) : plugin.Config.PreviewSeconds;
        }
    }

    private void DrawWaiting(float h, float x)
    {
        var t = plugin.Theme;
        var dl = ImGui.GetWindowDrawList();
        var text = $"+{Waiting} more";
        var size = UI.Draw.Size(text, true);
        var tall = size.Y + UI.Draw.Px(6);
        var w = size.X + UI.Draw.Px(12);
        var at = ImGui.GetCursorScreenPos();
        var next = ImGui.InvisibleButton("next", new Vector2(w, tall));
        var hover = ImGui.IsItemHovered();
        if (hover)
            UI.Draw.Tip("Show the next ones");
        ImGui.SameLine(0, 0);
        var clear = ImGui.InvisibleButton("clear", new Vector2(x, tall));
        var hoverClear = ImGui.IsItemHovered();
        if (hoverClear)
            UI.Draw.Tip("Clear them all");
        dl.AddRectFilled(at, at + new Vector2(w + x, tall), Theme.Alpha(hover ? t.Raise : t.Bg, 0.92f), tall / 2);
        UI.Draw.Text(new Vector2(at.X + UI.Draw.Px(10), UI.Draw.Top(at.Y + (tall / 2), true)), hover ? t.Ink : t.Dim, text, true);
        UI.Draw.Icon(
            FontAwesomeIcon.Times,
            at + new Vector2(w + (x / 2) - UI.Draw.Px(2), tall / 2),
            hoverClear ? t.Ink : t.Dim,
            UI.Draw.Px(10)
        );
        if (next)
            notes.RemoveAll(n => n.Up);
        if (clear)
            notes.RemoveAll(n => n.Up || !Held(n));
    }

    public sealed class Note
    {
        public required ChatMessage Message;
        public required DateTime Added;
        public string Dock = "";
        public double Left,
            Shown;
        public bool Up;
        public int More;

        public bool Tell => Convs.IsTell(Message.Conv);
    }

    private sealed record Call(string Id, FontAwesomeIcon Icon, Func<string> Text, double Seconds, DateTime Since, System.Action? Open);
}
