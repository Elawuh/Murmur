using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using Murmur.UI;

namespace Murmur;

// Whose messages show, and what is known about people.
public sealed partial class Plugin
{
    public bool IsMuted(ChatMessage m) => IsMutedPlugin(m) || IsMutedPerson(m);

    private bool IsMutedPlugin(ChatMessage m) =>
        Config.MutedPlugins.Count > 0 && PluginTags.Of(m) is { } from && Config.MutedPlugins.Contains(from.Id);

    public void MutePlugin(string id, bool on)
    {
        Config.MutedPlugins.RemoveAll(p => p == id);
        if (on)
            Config.MutedPlugins.Add(id);
        Previews.Drop(IsMuted);
        Save();
    }

    public bool IsMutedPerson(ChatMessage m) =>
        Mutes.All.Count > 0
        && m.Conv != Convs.Battle
        && (
            (m.Translation is { } t && Mutes.Has(t.Name, t.World))
            || (!m.Mine && m.Name.Length > 0 && Mutes.Has(m.Name, m.World))
            || IsMuted(m.Conv)
        );

    public bool IsMuted(string conv) =>
        Mutes.All.Count > 0 && Convs.IsTell(conv) && Convs.ReplyTarget(conv) is { } t && Mutes.Has(t.Name, t.World);

    public void Mute(string name, string world, TimeSpan? time)
    {
        foreach (var (n, w) in Alts.Everyone(name, world))
        {
            Mutes.Add(n, w, time is { } t ? DateTime.Now + t : null);
            var tell = Convs.Tell(n, w);
            Store.MarkRead(tell);
            Unnoticed.Opened(tell);
            if (Window.View == tell)
                Window.Open(Convs.Home);
            if (TellWindow && Config.Popouts.Remove(tell))
                Svc.Framework.RunOnTick(SyncPopouts);
        }

        Previews.Drop(IsMuted);
        Save();
    }

    public void Unmute(string name, string world)
    {
        var any = false;
        foreach (var (n, w) in Alts.Everyone(name, world))
            any |= Mutes.Remove(n, w);
        if (any)
            Save();
    }

    public void SetNickname(string name, string world, string nickname)
    {
        Nicknames.Give(Core.Alts.Key(name, world), nickname);
        Restyle();
        Save();
    }

    public IReadOnlyList<Moodle> MoodlesOf(string name, string world) =>
        Config.Moodles && !Mutes.Has(name, world) ? Moodles.Want(name, world) : [];

    public Acquaintance About(string name, string world)
    {
        var syncs = PairStats.Of(name, world)?.Syncs ?? [];
        var was = Config.HideNames ? [] : Renames.Before(Core.Alts.Key(name, world)).Select(Core.Alts.Split);
        return new Acquaintance
        {
            Name = name,
            Nickname = Config.HideNames ? "" : Nicknames.Of(name, world),
            Away = world.Length > 0 && world != HomeWorld,
            Friend = People.IsFriend(name, world),
            Company = People.IsCompany(name, world),
            Tag = Config.HideNames ? "" : People.TagOf(name, world),
            Finder = PairStats.IsFinder(name, world),
            Doing = UI.StatusLook.Of(Presence.Online, People.DoingNow(name, world), Config),
            PairedIn = syncs.Count == 0 ? People.SyncedBy(name, world) : "",
            Also = Alts.Others(name, world)
                .Select(o =>
                    UI.Names.Mask.On ? UI.Names.Mask.Name(o.Name)
                    : o.Name == name ? "on " + o.World
                    : $"{o.Name}, {o.World}"
                )
                .ToList(),
            Before = string.Join(
                ", ",
                was.Select(w =>
                    w.Name == name ? w.World
                    : w.World == world ? w.Name
                    : $"{w.Name} on {w.World}"
                )
            ),
            Syncs = syncs,
        };
    }

    public void HideNames(bool on)
    {
        Config.HideNames = on;
        Save();
    }

    private IEnumerable<string> GameWords() =>
        Phrases
            .All.Select(p => p.Text)
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.World>().Where(w => w.IsPublic).Select(w => w.Name.ExtractText()))
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.PlaceName>().Select(p => p.Name.ExtractText()))
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Item>().Select(i => i.Name.ExtractText()))
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Mount>().Select(m => m.Singular.ExtractText()))
            .Concat(Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Companion>().Select(m => m.Singular.ExtractText()));

    private IEnumerable<string> KnownWords() =>
        Config.OwnWords.Append(PlayerName).Concat(Store.People.Select(p => p.Name)).Concat(People.Friends).Concat(Jobs.Names.All);

    public bool LearnNames()
    {
        var mask = Names.Mask;
        mask.Learn(PlayerName, true);
        var news = false;
        foreach (var p in Store.People)
            news |= mask.Learn(p.Name, true);
        foreach (var c in Store.Tells)
            if (Convs.ReplyTarget(c) is { } t)
                news |= mask.Learn(t.Name, true);
        foreach (var n in People.Friends)
            news |= mask.Learn(n, true);
        foreach (var p in Svc.Party)
            mask.Learn(p.Name.TextValue, true);
        // Everyone around: only in full, or half the words in a busy city would be covered.
        foreach (var n in Jobs.Names.All)
            mask.Learn(n, false);
        return news;
    }
}
