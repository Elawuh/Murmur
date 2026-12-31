using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;
using SavedLog = Murmur.Game.GameLog;

public sealed unsafe partial class WindowTests
{
    // What was said while Murmur was being loaded again.
    private void TestReload()
    {
        const string Me = "Juno Farrow@Gilgamesh";
        var log = new List<SavedLog.Line>();
        var (from, count, clock) = (SavedLog.From, SavedLog.Count, SavedLog.Now);
        var second = 100;
        SavedLog.From = first => log.Skip(first).ToList();
        SavedLog.Count = () => log.Count;
        SavedLog.Now = () => second;

        SavedLog.Line Line(string text, string name = "Hale Winter", XivChatType type = XivChatType.Say) =>
            new(
                type,
                new SeString(new PlayerPayload(name, 63), new TextPayload(name), RawPayload.LinkTerminator),
                new SeString(new TextPayload(text)),
                XivChatRelationKind.OtherPlayer,
                XivChatRelationKind.None,
                second
            );

        string Texts(IEnumerable<SavedLog.Line> all) => string.Join(",", all.Select(l => l.Text.TextValue));

        log.Add(Line("long ago"));
        var first = new LastHeard();
        first.Clear();
        Ok("reload: nothing is missed the first time", first.Missed(Me).Count == 0);
        // Fifteen minutes in which everything was heard.
        for (; second < 1000; second++)
            log.Add(Line("heard"));
        first.Leave(Me);
        log.Add(Line("in the same second"));
        second += 3;
        log.Add(Line("meanwhile"));
        log.Add(Line("without a time") with { Time = 0 });
        var next = new LastHeard();
        next.Unkept();
        log.Add(Line("before it was ready"));
        Ok(
            "reload: just what came in between is found",
            Texts(next.Missed(Me)) is var got && got == "in the same second,meanwhile,without a time,before it was ready",
            got
        );
        Ok("reload: only once", next.Missed(Me).Count == 0);
        next.Leave(Me);
        next = new LastHeard();
        Ok("reload: nothing when it was quiet", next.Missed(Me).Count == 0);
        next.Leave(Me);
        log.Add(Line("after a quiet time"));
        Ok("reload: also right after another one", Texts(new LastHeard().Missed(Me)) is var calm && calm == "after a quiet time", calm);
        next.Leave(Me);
        log.Add(Line("theirs"));
        Ok("reload: not for another character", new LastHeard().Missed("Sela Marsh@Gilgamesh").Count == 0);
        Ok("reload: it is used up then", new LastHeard().Missed(Me).Count == 0);
        next.Leave("");
        Ok("reload: nor when nobody was logged in", new LastHeard().Missed(Me).Count == 0);

        var login = new LastHeard();
        login.Unkept();
        log.Add(Line("welcome"));
        login.Unkept();
        log.Add(Line("news"));
        Ok("reload: the first lines after logging in too", Texts(login.Missed(Me)) is var early && early == "welcome,news", early);

        login.Leave(Me);
        log.Clear();
        Ok("reload: a log that started over", new LastHeard().Missed(Me).Count == 0);
        log.Add(Line("old one"));
        second += 60;
        SavedLog.Count = () => 0;
        login.Leave(Me);
        SavedLog.Count = () => log.Count;
        log.Add(Line("new one"));
        Ok("reload: nothing from long before", Texts(new LastHeard().Missed(Me)) is var late && late == "new one", late);

        // In the chat itself.
        var (store, c) = (plugin.Store, plugin.Config);
        store.Clear();
        plugin.Window.Open(Convs.Home);
        log.Clear();
        var now = (int)DateTimeOffset.Now.ToUnixTimeSeconds();
        // The game's clock is seven seconds ahead of the computer's.
        const int Ahead = 7;
        second = now - 5 + Ahead;
        var kept = (LastHeard)typeof(ChatListener).GetField("heard", Any)!.GetValue(plugin.Listener)!;
        kept.Clear();
        log.Add(Line("before the reload"));
        kept.Unkept();
        second = now - 3 + Ahead;
        log.Add(Line("are you there?", type: XivChatType.TellIncoming));
        log.Add(Line("said meanwhile"));
        var previews = 0;
        void Count(ChatMessage _) => previews++;
        plugin.Listener.Received += Count;
        second = (int)DateTimeOffset.Now.ToUnixTimeSeconds() + Ahead;
        plugin.Listener.CatchUp();
        plugin.Listener.Received -= Count;
        Frames(4);
        var tell = store.Tells.FirstOrDefault() ?? "";
        Ok(
            "reload: they are in the chat",
            store.Get(Convs.Near) is [{ Text: "said meanwhile", Name: "Hale Winter" }],
            store.Get(Convs.Near).Count
        );
        Ok("reload: a tell is new", store.Unread(tell) == 1, store.Unread(tell));
        Ok("reload: without a preview each", previews == 0, previews);
        var time = store.Get(Convs.Near)[^1].Time;
        Ok(
            "reload: with the time they were said",
            Math.Abs((time - DateTimeOffset.FromUnixTimeSeconds(now - 3).LocalDateTime).TotalSeconds) <= 1,
            time
        );

        SavedLog.From = _ => throw new InvalidOperationException("test");
        kept.Unkept();
        var before = errors.Count;
        plugin.Listener.CatchUp();
        Ok("reload: a log that can't be read does no harm", errors.Count == before + 1, errors.Count - before);
        errors.RemoveRange(before, errors.Count - before);
        (SavedLog.From, SavedLog.Count, SavedLog.Now) = (from, count, clock);
        kept.Clear();
        store.Clear();
        Frames(3);
    }
}
