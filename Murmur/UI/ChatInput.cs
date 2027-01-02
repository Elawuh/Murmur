using System.Text;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.Text;

namespace Murmur.UI;

public sealed partial class ChatInput
{
    public const int BufferSize = 8000;
    private const int ListRows = 6;

    private readonly Plugin plugin;
    private readonly string? own;
    private readonly Action? scroll;
    private Target? home;
    private readonly Completer completer;
    private readonly Picker picker;
    private readonly ImGui.ImGuiInputTextCallbackDelegate callback;
    private readonly byte[] buffer = new byte[BufferSize];
    private readonly Dictionary<string, (string Text, int Sent)> drafts = [];
    private readonly List<string> sentLines;
    private readonly Dictionary<string, Target> tabTargets = [];

    // Text and cursor, as the plugin sees them, and the same text with line breaks where it wraps. Those stand
    // in for spaces, so a position is the same in both. While the box is active ImGui keeps its own copy
    // ("held"), so changes from outside are applied inside its callback.
    private string text = "",
        shown = "",
        held = "";
    private int caret,
        heldCaret;
    private static int enterFrame = -1;
    private bool active,
        focusNext,
        goesOn,
        settleCaret,
        changed,
        onlyWrap;
    private readonly UndoLog undo = new();
    private readonly SpellMarks marks;
    private readonly AutoFix fixer;
    private (Target To, DateTime At)? spoke;
    private bool meant;
    private (string To, DateTime At) question = ("", default);
    private string unsent = "";
    private bool tall,
        overflow;
    private int lines = 1;
    private float shortWidth,
        wrapWidth = float.MaxValue,
        wrappedAt = float.MaxValue;
    private int keepCaret = -1;
    private int partsSent;
    private DateTime slashAt;
    private int slashFrame;
    private int historyAt = -1;
    private Completer.Result list = Completer.Result.None;
    private int selected = -1;
    private bool asked,
        closed;
    private string listFor = "\0";
    private int tab,
        move;
    private readonly StreamView sketch;
    private (string Text, Target To, string Name) previewFor = ("", Target.Say, "");
    private ChatMessage? preview;
    private string error = "";
    private DateTime errorUntil;

    public Target Target { get; private set; } = Target.Say;

    public void Rest() => active = false;

    public bool Active => active || (own is null && plugin.Compose.Active);

    private bool Big => own is null && plugin.Compose.IsOpen;

    public string Text => text;

    // Asked to be typed in, but not drawn since.
    public bool Wanted => focusNext;

    public int PartsSent => partsSent;

    public bool HasText => text.Length > 0;

    public bool Asking => question.To == Target.Prefix && text.Length > 0 && DateTime.UtcNow - question.At < TimeSpan.FromSeconds(15);

    // Replaced in tests.
    public static Func<string, string> NameFor = GameActions.NameFor;
    public static Func<string, string> LinkFor = GameActions.LinkFor;

    private readonly record struct Standin(string Sign, string Words, bool Someone);

    // Who <t> and the like stand for, and what is linked. Not while the list is open, which says it as well.
    private List<Standin> Standing()
    {
        if (!plugin.Config.ShowMeant || !text.Contains('<') || (list.Items.Count > 0 && active))
            return [];
        if (meantFor != text || (DateTime.UtcNow - meantAt).TotalSeconds > 0.2)
            (meantFor, meantAt, stands) = (
                text,
                DateTime.UtcNow,
                [
                    .. Placeholders.In(text).Select(s => new Standin(s, NameFor(s), true)),
                    .. Placeholders.Links(text).Select(s => new Standin(s, LinkFor(s), false)),
                ]
            );
        return stands;
    }

    private string meantFor = "";
    private DateTime meantAt;
    private List<Standin> stands = [];

    private string Notice =>
        DateTime.UtcNow < errorUntil ? error
        : Asking ? $"This goes to {Names.Of(Target)}. Enter again to send it"
        : plugin.Unsent.WaitingIn(this) is > 0 and var n ? $"{n} waiting. Click to take back"
        : DateTime.UtcNow < thanks ? "=^o^=  Nya!"
        : "";

    private bool ShowsWaiting => DateTime.UtcNow >= errorUntil && !Asking && plugin.Unsent.WaitingIn(this) > 0;

    private static float BarHeight => UI.Draw.Fit(UI.Draw.Px(32));

    private static float RowHeight => ImGui.GetTextLineHeight() + UI.Draw.Px(5);

    private int Rows => own is null ? ListRows : Math.Clamp((int)(ImGui.GetWindowHeight() * 0.45f / RowHeight), 2, ListRows);

    private float TextHeight => lines * ImGui.GetTextLineHeight();

    public ChatInput(Plugin plugin, string? own = null, Action? scroll = null)
    {
        this.plugin = plugin;
        (this.own, this.scroll) = (own, scroll);
        sketch = new StreamView(plugin, "sketch");
        sentLines = own is null ? [] : plugin.Window.Input.sentLines;
        completer = new Completer(
            plugin.Phrases,
            plugin.Actions.Commands,
            People,
            () => Travel.Trips(plugin.People.FriendList),
            PluginHelp.Of,
            Abilities.After,
            (kind, what) => plugin.Config.IsKept(kind, what),
            (name, world) => Names.Mask.On ? "" : plugin.Nicknames.Of(name, world)
        );
        picker = new Picker(plugin, this);
        marks = new SpellMarks(plugin);
        fixer = new AutoFix(plugin.Spelling.Fix);
        // Kept in a field: ImGui calls it from native code, so it must never be collected.
        callback = Callback;
    }

    public List<string> Parts() => text.Trim().Length > 0 ? plugin.Outbox.Parts(Said, Target, partsSent) : [];

    private (string Text, int Sent, CatMode Mode) saidFor = ("", 0, CatMode.Off);
    private string said = "";

    // What is sent, which is what was typed unless a cat says it.
    private string Said
    {
        get
        {
            if (!plugin.Config.CatsFound)
                return text;
            if (saidFor != (text, partsSent, plugin.Config.CatMode))
            {
                saidFor = (text, partsSent, plugin.Config.CatMode);
                said = plugin.Cats.Turn(text, partsSent, plugin.Config.CatMode);
            }

            return said;
        }
    }

    public IReadOnlyList<(string, string)> People() =>
        plugin
            .Store.People.Concat(Svc.Party.Select(p => (p.Name.TextValue, p.World.ValueNullable?.Name.ExtractText() ?? "")))
            .Where(p => p.Item1.Length > 0 && p.Item1 != plugin.PlayerName)
            .Distinct()
            .ToList();

    public void Reset()
    {
        drafts.Clear();
        tabTargets.Clear();
        sentLines.Clear();
        home = null;
        CatGoesHome();
        Target = Target.Say;
        spoke = null;
        SetText("", 0);
        undo.Clear("");
        partsSent = 0;
    }

    public void Focus()
    {
        if (Big)
            plugin.Compose.Focus();
        else
            focusNext = true;
        if (ImGui.GetFrameCount() == enterFrame)
        {
            goesOn = true;
            KeepKeys();
        }
    }

    // Enter lets go of the box, and it takes a frame to get back in. When the game lags that is long enough to type
    // something: without this, those keys would go to the game.
    public static void KeepKeys() => ImGui.GetCurrentContext().WantTextInputNextFrame = 1;

    private void CatchUp()
    {
        if (!goesOn || active || ImGui.GetFrameCount() - enterFrame > 5)
        {
            goesOn = false;
            return;
        }

        KeepKeys();
        var typed = "";
        ref var queue = ref ImGui.GetIO().InputQueueCharacters;
        for (var i = 0; i < queue.Size; i++)
            if (!char.IsControl((char)queue[i]))
                typed += (char)queue[i];
        if (typed.Length > 0)
            Insert(typed, false);
    }

    public void Attach()
    {
        SetText(text, text.Length);
        Focus();
    }

    public void StartCommand(string s)
    {
        if (!HasText)
            SetText(s, s.Length);
        (slashAt, slashFrame) = (DateTime.UtcNow, ImGui.GetFrameCount());
        Focus();
    }

    public void SetTarget(Target t, string? carry = null)
    {
        if (t.Prefix == Target.Prefix && carry is null)
            return;
        if (t.Prefix != Target.Prefix)
        {
            meant = false;
            drafts[Target.Prefix] = (carry is null ? text : "", carry is null ? partsSent : 0);
            Target = t;
            var d = drafts.GetValueOrDefault(t.Prefix, ("", 0));
            partsSent = string.IsNullOrEmpty(carry) ? d.Item2 : 0;
            var next = string.IsNullOrEmpty(carry) ? d.Item1 : carry;
            SetText(next, next.Length);
            undo.Clear(next);
        }
        else
            SetText(carry!, carry!.Length);
    }

    public void Insert(string s, bool apart = true)
    {
        var at = Math.Clamp(caret, 0, text.Length);
        var space = apart && at > 0 && text[at - 1] != ' ' && !s.StartsWith(' ') ? " " : "";
        SetText(text[..at] + space + s + text[at..], at + space.Length + s.Length);
    }

    public void SetText(string s, int at)
    {
        while (Encoding.UTF8.GetByteCount(s) > BufferSize - 1)
            s = s[..^2];
        Put(s, at);
        settleCaret = true;
        onlyWrap = false;
    }

    private void Put(string s, int at)
    {
        if (!changed)
            heldCaret = Math.Clamp(caret, 0, held.Length);
        text = s;
        caret = Math.Clamp(at, 0, s.Length);
        shown = Flow(s);
        Array.Clear(buffer);
        Encoding.UTF8.GetBytes(shown, buffer);
        changed = active;
        if (!active)
            held = shown;
    }

    private void Rewrap()
    {
        onlyWrap = !changed || onlyWrap;
        Put(text, caret);
    }

    private string Flow(string s) => SoftWrap.Flow(s, wrappedAt = wrapWidth, p => ImGui.CalcTextSize(p).X);

    public void AddLink(string placeholder)
    {
        if (!text.Contains(placeholder))
            Insert(placeholder + " ");
        if (own is null)
            plugin.Window.Focus(null, "");
        else
            Focus();
    }

    public void Fail(string message) => (error, errorUntil) = (message, DateTime.UtcNow.AddSeconds(5));

    private bool Outbox() => plugin.Outbox.MeansCommand(Said, partsSent);

    public (string Text, int Caret)? Correct(string before, string now, int at) =>
        plugin.Config is { Spelling: true, AutoCorrect: true } ? fixer.Step(before, now, at, DateTime.UtcNow) : null;

    public void Note() => undo.Note(text, caret, DateTime.UtcNow);

    public bool Undo()
    {
        var io = ImGui.GetIO();
        if (!io.KeyCtrl || io.KeyAlt)
            return false;
        var dir = ImGui.IsKeyPressed(ImGuiKey.Z)
            ? io.KeyShift
                ? 1
                : -1
            : ImGui.IsKeyPressed(ImGuiKey.Y)
                ? 1
                : 0;
        if (dir == 0)
            return false;
        Note();
        if (undo.Step(dir) is not { } s)
            return true;
        SetText(s.Text, s.Caret);
        CloseList();
        return true;
    }

    private void Arrows()
    {
        if (!active || ImGui.GetIO() is { KeyCtrl: true } or { KeyShift: true } or { KeyAlt: true })
            return;
        var dir =
            ImGui.IsKeyPressed(ImGuiKey.UpArrow) ? -1
            : ImGui.IsKeyPressed(ImGuiKey.DownArrow) ? 1
            : 0;
        if (dir == 0)
            return;
        var at = Math.Clamp(caret, 0, shown.Length);
        if (list.Items.Count > 0)
            keepCaret = at;
        else if (dir < 0 ? shown.IndexOf('\n', 0, at) >= 0 : shown.IndexOf('\n', at) >= 0)
            return;
        move = dir;
    }

    // Enter after a bare /p switches as well, as it does in the game.
    private bool SwitchChannel(bool entered = false)
    {
        if (!(entered || plugin.Config.SwitchAsTyped) || !text.StartsWith('/') || text.Contains(SoftWrap.Break))
            return false;
        var line = plugin.Outbox.Addressed(entered ? text.Trim() + " " : text, Target, out var problem);
        if (entered && CommandParser.NameIn(line) is { Length: > 0 } name)
            line = $"/tell {name}@{plugin.WorldOf(name)} ";
        var r = CommandParser.Parse(line);
        if (entered && problem is not null)
        {
            Fail(problem);
            Focus();
            return true;
        }
        if (r.Kind == CommandParser.Kind.None || r.Target?.Chan == Chan.Echo || (entered && r.Rest.Length > 0))
            return false;
        var target = r.Target;
        if (r.Kind == CommandParser.Kind.Reply)
        {
            if (plugin.Actions.ReplyTo() is not { } who)
            {
                if (r.Rest.Length == 0)
                    Fail("Nobody has sent you a tell yet.");
                if (entered)
                    Focus();
                return entered;
            }

            target = new Target(Chan.Tell, 0, who.Name, who.World);
        }

        if (!Takes(target!))
        {
            if (entered)
                WriteElsewhere(target!);
            return entered;
        }

        CloseList();
        SetTarget(target!, r.Rest);
        Meant();
        if (entered)
            Focus();
        return true;
    }

    // A channel this popout isn't for. The game would switch its own chat to it, and typing would stop here.
    private void WriteElsewhere(Target t)
    {
        SetText("", 0);
        undo.Clear("");
        CloseList();
        if (plugin.PanelFor(t) is { } panel && panel.Input.Takes(t))
        {
            plugin.Panels.Raise(t.Conv);
            panel.Input.ReplyTo(t);
        }
        else
            plugin.Window.Focus(t, "");
    }

    public const float LeastPause = 0.5f;

    // While Enter is held, the rest of a long message follows with a pause in between.
    public bool NextIsDue =>
        partsSent > 0 && (DateTime.UtcNow - plugin.Outbox.LastSent).TotalSeconds >= Math.Max(LeastPause, plugin.Config.HeldPause);

    // The other way round: sends and stops typing, or keeps on when it would have stopped.
    private bool OtherWay =>
        ImGui.GetIO() is { KeyAlt: false } io
        && plugin.Config.OtherSend switch
        {
            SendKey.Ctrl => io.KeyCtrl && !io.KeyShift,
            SendKey.Shift => io.KeyShift && !io.KeyCtrl,
            _ => false,
        };

    public void Send(bool otherWay = false)
    {
        if (SwitchChannel(true))
            return;

        if (Outbox() && !text.Contains(SoftWrap.Break) && plugin.Commands.Find(Said, out var after) is { } custom)
        {
            RunCustom(custom, after);
            return;
        }

        var parts = Parts();
        if (parts.Count == 0)
            return;
        if (AskFirst())
        {
            CloseList();
            Focus();
            return;
        }

        // A cat's message comes back as it was typed.
        var typed = Said != text && parts.Count == 1 ? text.Trim() : parts[0];
        var line =
            plugin.Config.NumberParts && !Outbox() && !Several
                ? Splitter.Number(parts[0], partsSent + 1, partsSent + parts.Count)
                : parts[0];
        if (Outbox())
            line = plugin.Outbox.Addressed(line, Target, out _);
        var to = Outbox() ? CommandParser.Parse(line).Target : Target;
        var part = parts.Count > 1 || partsSent > 0;
        var held = to is not null && plugin.Unsent.Holds(to);
        if (
            (
                !held ? plugin.Outbox.Send(line, Target)
                : part ? "The messages before it are still waiting"
                : plugin.Unsent.Hold(to!, line, Target, this)
            ) is
            { } problem
        )
        {
            Fail(problem);
            Focus();
            return;
        }

        if (to is not null && to.Chan != Chan.Echo)
        {
            spoke = (to, DateTime.UtcNow);
            plugin.Window.Input.CatSees(PetCat.Heart);
        }

        if (to is not null)
        {
            plugin.Online.Wrote(to);
            if (!held)
                plugin.Unsent.Sent(to, line, Target, typed, part, this);
        }
        (question, meant) = (("", default), false);
        sentLines.Remove(typed);
        sentLines.Add(typed);
        if (sentLines.Count > 50)
            sentLines.RemoveAt(0);
        historyAt = -1;
        partsSent = parts.Count > 1 ? partsSent + 1 : 0;
        var rest = string.Join(text.Contains(SoftWrap.Break) ? $"{SoftWrap.Break} " : " ", parts.Skip(1));
        SetText(rest, rest.Length);
        undo.Clear(rest);
        CloseList();
        if (scroll is null)
            plugin.Window.ShowEnd();
        else
            scroll();
        if (plugin.Config.KeepFocus != otherWay || rest.Length > 0)
            Focus();
    }

    private void RunCustom(CustomCommand c, string after)
    {
        CloseList();
        if (plugin.Commands.Run(c, Target, after) is { } problem)
        {
            Fail(problem);
            Focus();
            return;
        }

        sentLines.Remove(text.Trim());
        sentLines.Add(text.Trim());
        (historyAt, partsSent) = (-1, 0);
        SetText("", 0);
        undo.Clear("");
        if (plugin.Config.KeepFocus)
            Focus();
    }

    // Ctrl+Z brings the text back.
    private void ClearText()
    {
        Note();
        SetText("", 0);
        Note();
        (question, historyAt, partsSent) = (("", default), -1, 0);
        CloseList();
        Focus();
    }

    private int Callback(ref ImGuiInputTextCallbackData data)
    {
        try
        {
            if (data.EventFlag == ImGuiInputTextFlags.CallbackCharFilter)
                return PicksOne((char)data.EventChar) ? 1 : 0;
            var now = Encoding.UTF8.GetString(data.BufTextSpan);
            var at = Encoding.UTF8.GetCharCount(data.BufTextSpan[..Math.Clamp(data.CursorPos, 0, data.BufTextLen)]);
            var newLine =
                ImGui.GetIO().KeyCtrl && !OtherWay && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter));
            if (changed && onlyWrap)
            {
                var (raw, c) = now == held ? (text, settleCaret ? caret : at) : SoftWrap.Read(now, held, at, newLine);
                Write(ref data, raw, c);
                settleCaret = false;
            }
            else if (changed)
            {
                // A key pressed in the same frame has already gone into the old text. Carry it over.
                var added = now.Length - held.Length;
                var extra =
                    added > 0
                    && now.StartsWith(held[..heldCaret], StringComparison.Ordinal)
                    && now.EndsWith(held[heldCaret..], StringComparison.Ordinal)
                        ? now.Substring(heldCaret, added).Replace('\n', ' ')
                        : "";
                Write(ref data, text[..caret] + extra + text[caret..], caret + extra.Length);
                settleCaret = false;
            }
            else if (now != held)
            {
                var (raw, c) = SoftWrap.Read(now, held, at, newLine);
                if (raw == now && Flow(raw) == now)
                    (text, shown, held, caret) = (raw, now, now, c);
                else
                    Write(ref data, raw, c);
                settleCaret = false;
            }
            else if (settleCaret || keepCaret >= 0)
            {
                // Focusing from code selects everything; typing would then wipe the draft.
                if (keepCaret >= 0)
                    caret = keepCaret;
                settleCaret = false;
                caret = Math.Clamp(caret, 0, text.Length);
                data.CursorPos = Encoding.UTF8.GetByteCount(shown.AsSpan(0, caret));
                data.ClearSelection();
            }
            else
                caret = at;

            if (data.EventFlag == ImGuiInputTextFlags.CallbackCompletion)
                tab = ImGui.GetIO().KeyShift ? -1 : 1;
        }
        catch (Exception e)
        {
            Svc.Log.Error(e, "Text box callback failed");
        }
        return 0;
    }

    private void Write(ref ImGuiInputTextCallbackData data, string raw, int at)
    {
        text = raw;
        caret = Math.Clamp(at, 0, raw.Length);
        shown = held = Flow(raw);
        changed = false;
        data.DeleteChars(0, data.BufTextLen);
        data.InsertChars(0, shown);
        data.CursorPos = Encoding.UTF8.GetByteCount(shown.AsSpan(0, caret));
        data.ClearSelection();
    }
}
