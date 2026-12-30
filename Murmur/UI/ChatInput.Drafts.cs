using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class ChatInput
{
    public bool Settled()
    {
        var now = Names.ReplyTarget(own!);
        if (now is not null && now.Prefix != home?.Prefix)
        {
            SetTarget(now);
            home = now;
        }
        else if (
            now is null
            && home is null
            && plugin.Store.Tells.FirstOrDefault() is { } tell
            && Own().Any()
            && Convs.ReplyTarget(tell) is { } last
        )
        {
            SetTarget(last);
            home = last;
        }
        return home is not null;
    }

    private IEnumerable<Target> Own()
    {
        if (own == Convs.Near)
            return [Target.Say, new Target(Chan.Yell), new Target(Chan.Shout)];
        if (Names.Tab(own!) is not { } tab)
            return Convs.ReplyTarget(own!) is { } one ? [one] : [];
        var all = Sources.All.Where(tab.Has).Select(Sources.Target).OfType<Target>();
        return tab.Has(Sources.Tells) ? all.Concat(plugin.Store.Tells.Take(5).Select(Convs.ReplyTarget).OfType<Target>()) : all;
    }

    public void ReplyTo(Target t)
    {
        SetTarget(t);
        Meant();
        Focus();
    }

    // A message that wasn't sent goes in front of what has been typed since.
    public void PutBack(Target t, string unsent)
    {
        SetTarget(t);
        Meant();
        partsSent = Math.Max(0, partsSent - 1);
        Note();
        SetText(text.Length > 0 ? unsent + " " + text : unsent, unsent.Length);
        Note();
        Focus();
    }

    private string takenBack = "";
    private bool several;

    // Messages of their own don't get numbers the way parts of a long one do.
    private bool Several => several && (partsSent > 0 || text == takenBack);

    // What the game refused because it came too fast, each on a line of its own to be sent again. Not if something
    // else is being written.
    public bool TakeBack(Target t, string unsent)
    {
        if (!plugin.Config.TakeBack || t.Prefix != Target.Prefix)
            return false;
        var apart = $"{SoftWrap.Break} ";
        if (partsSent > 0)
        {
            // The rest of it is still there.
            takenBack = unsent + apart + text;
            partsSent--;
        }
        else if (string.IsNullOrWhiteSpace(text))
            (takenBack, several) = (unsent, false);
        else if (text == takenBack)
            (takenBack, several) = (takenBack + apart + unsent, true);
        else
            return false;
        Note();
        SetText(takenBack, takenBack.Length);
        Note();
        return true;
    }

    // In front of what is being written, each on a line of its own.
    private void TakeAllBack(List<string> lines)
    {
        if (text.Length > 0)
            lines.Add(text);
        (takenBack, several) = (string.Join($"{SoftWrap.Break} ", lines), lines.Count > 1);
        Note();
        SetText(takenBack, takenBack.Length);
        Note();
        Focus();
    }

    public bool Takes(Target t) =>
        own is null
        || Own().Any(o => o.Prefix == t.Prefix)
        || (own == Convs.Party && t.Chan == Chan.Alliance)
        || (t.Chan == Chan.Tell && Names.Tab(own)?.Has(Sources.Tells) == true);

    public string Take(Target t)
    {
        var had = Written(t);
        if (t.Prefix == Target.Prefix)
        {
            SetText("", 0);
            undo.Clear("");
            partsSent = 0;
        }
        else
            drafts.Remove(t.Prefix);
        return had;
    }

    public void Give(string prefix, string s)
    {
        if (s.Trim().Length == 0)
            return;
        var had = prefix == Target.Prefix ? text : drafts.GetValueOrDefault(prefix, ("", 0)).Item1;
        var all = had.Length > 0 ? $"{had.TrimEnd()} {s}" : s;
        if (prefix == Target.Prefix)
            SetText(all, all.Length);
        else
            drafts[prefix] = (all, drafts.GetValueOrDefault(prefix, ("", 0)).Item2);
    }

    public void Leave(string tab)
    {
        tabTargets[tab] = Target;
        meant = false;
    }

    public void Meant() => meant = true;

    private bool AskFirst()
    {
        if (
            own is not null
            || !plugin.Config.AskFirst
            || meant
            || partsSent > 0
            || Outbox()
            || Target.Chan is not (Chan.Shout or Chan.Yell or Chan.FreeCompany)
        )
            return false;
        if (spoke is not { } last || last.To.Prefix == Target.Prefix || DateTime.Now - last.At > TimeSpan.FromMinutes(10))
            return false;
        if (Asking)
            return DateTime.Now - question.At < TimeSpan.FromSeconds(0.4);
        question = (Target.Prefix, DateTime.Now);
        return true;
    }

    public Target? Returning(string tab, Target? own) =>
        tabTargets.TryGetValue(tab, out var t) && (own is null || Written(t).Length > 0) ? t : own;

    private string Written(Target t) => t.Prefix == Target.Prefix ? text : drafts.GetValueOrDefault(t.Prefix, ("", 0)).Item1;

    public bool HasDraft(string tab)
    {
        var t = tabTargets.TryGetValue(tab, out var left) && Written(left).Trim().Length > 0 ? left : Names.ReplyTarget(tab);
        return t is not null && t.Prefix != Target.Prefix && Written(t).Trim().Length > 0;
    }

    public Dictionary<string, string> Export()
    {
        var all = drafts.Where(d => d.Key != Target.Prefix && d.Value.Text.Trim().Length > 0).ToDictionary(d => d.Key, d => d.Value.Text);
        if (text.Trim().Length > 0)
            all[Target.Prefix] = text;
        return all;
    }

    public void Import(IReadOnlyDictionary<string, string> saved)
    {
        foreach (var (prefix, s) in saved)
            if (prefix.StartsWith('/'))
                drafts[prefix] = (s, 0);
        if (text.Length == 0 && saved.TryGetValue(Target.Prefix, out var mine))
            SetText(mine, mine.Length);
    }

    public void SetWritten(string s)
    {
        text = s;
        caret = s.Length;
        historyAt = -1;
        if (s.Length == 0)
            partsSent = 0;
    }
}
