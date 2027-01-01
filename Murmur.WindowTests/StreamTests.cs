using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;
using Murmur;
using Murmur.Core;
using Murmur.Game;
using Murmur.Store;

public sealed unsafe partial class WindowTests
{
    private readonly List<Delegate> onLog = [];
    private Delegate? onPop;
    private bool posing;
    private List<PartyChange.Member>? party = [];
    private readonly List<(string Name, string World)> aimed = [];
    private readonly List<string> pictures = [];
    private List<(string Name, Calls.Answer Answer)> replies = [];
    private (bool Queued, bool Inside) duty2;

    private void ReplaceGameCalls()
    {
        Murmur.UI.ChatInput.NameFor = _ => "";
        plugin.PartyWatch.Read = () => party;
        plugin.EmoteBack.IsNear = (n, _) => n != "Corin Bly";
        plugin.EmoteBack.Target = (n, wo) => aimed.Add((n, wo));
        plugin.Calls.ReadAnswers = () => replies;
        plugin.Calls.ReadDuty = () => duty2;
        plugin.Picture.Deliver = (dl, size, done) =>
        {
            var name = "40-picture-" + (pictures.Count + 1);
            Paint.SaveList(Path.Combine(outDir, name + ".bmp"), (int)size.X, (int)size.Y, dl);
            pictures.Add(Paint.Letters(dl));
            done(true);
        };
    }

    private void GameLog(uint id, string from = "", string to = "", ushort toWorld = 63)
    {
        static ILogMessageEntity Who(string n, ushort world) =>
            Fake.Of<ILogMessageEntity>(
                ("get_Name", _ => new ReadOnlySeString(System.Text.Encoding.UTF8.GetBytes(n))),
                ("get_HomeWorldId", _ => world),
                ("get_IsPlayer", _ => n.Length > 0)
            );
        var m = Fake.Of<ILogMessage>(
            ("get_LogMessageId", _ => id),
            ("get_SourceEntity", _ => Who(from, 63)),
            ("get_TargetEntity", _ => Who(to, toWorld))
        );
        foreach (var d in onLog.ToList())
            d.DynamicInvoke(m);
    }

    private void TestStream()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Corin = "Corin Bly",
            Miri = "Miri Ashdown",
            Me = "Wren Halloway";
        var (w, here, config) = (plugin.Window, plugin.HomeWorld, plugin.Config);
        var io = ImGui.GetIO();
        object Field(object o, string n) => o.GetType().GetField(n, Any)!.GetValue(o)!;
        var stream = (Murmur.UI.StreamView)Field(w, "stream");
        void Park()
        {
            io.AddMousePosEvent(890, 20);
            Frames(2);
        }
        void Tick()
        {
            typeof(Murmur.Plugin).GetField("nextCheck", Any)!.SetValue(plugin, default(DateTime));
            Frames(1);
        }
        void Scroll(float by)
        {
            io.AddMousePosEvent(w.At.X + 200, w.At.Y + 120);
            Frames(2);
            io.AddMouseWheelEvent(0, by);
            Frames(4);
        }
        string See()
        {
            Frames(2);
            return Paint.Letters();
        }
        plugin.HideNames(false);
        plugin.Settings.IsOpen = false;
        plugin.Compose.IsOpen = false;
        w.Open(Convs.Near);
        Clear();
        plugin.Side.Show("");
        config.WatchPopup = false;
        config.SaveHistory = false;
        plugin.Previews.Seen(Convs.Home);
        foreach (var c in new[] { Convs.Near, Convs.Company, Convs.Party, Convs.Alerts, Convs.Tell(Miri, here), Convs.Tell(Hale, here) })
            plugin.Previews.Seen(c);

        w.Open(Convs.Company);
        Park();
        for (var i = 0; i < 25; i++)
            Say(XivChatType.FreeCompany, i % 2 == 0 ? Hale : Juno, "older talk number " + i);
        Frames(3);
        Ok("no button at the end", stream.Behind == 0 && !See().Contains("new"));
        Scroll(4);
        Say(XivChatType.FreeCompany, Juno, "first one missed");
        Say(XivChatType.FreeCompany, Hale, "second one missed");
        Say(XivChatType.FreeCompany, Me, "my own does not count");
        Say(XivChatType.FreeCompany, Juno, "third one missed");
        Frames(3);
        Ok("three new ones are counted", stream.Behind == 3, stream.Behind);
        Ok("and the list stays put", See() is var up && up.Contains("3new") && !up.Contains("onemissed"));
        Shot("35-newest");
        var jump = LineOf("3new");
        ClickOn(jump.X + 6, jump.Y + 8);
        Frames(4);
        Ok("the button goes to the newest", stream.Behind == 0 && See().Contains("thirdonemissed"), stream.Behind);
        Ok("and is gone", !Paint.Letters().Contains("3new"));

        Say(XivChatType.FreeCompany, Hale, "read before leaving");
        Frames(2);
        w.Open(Convs.Near);
        Frames(3);
        Say(XivChatType.FreeCompany, Hale, "said while away");
        Say(XivChatType.FreeCompany, Juno, "this as well");
        Frames(2);
        w.Open(Convs.Company);
        Park();
        Ok("a line shows where you left off", stream.NewFrom?.Text == "said while away" && See().Contains("New"), stream.NewFrom?.Text);
        Shot("36-new-line");
        Say(XivChatType.FreeCompany, Hale, "one more now");
        Frames(3);
        Ok("it stays where it was", stream.NewFrom?.Text == "said while away");
        Say(XivChatType.FreeCompany, Me, "caught up");
        Frames(3);
        Ok("answering takes it away", stream.NewFrom is null);
        TestTabbedOut(stream);
        w.Open(Convs.Near);
        Frames(2);
        w.Open(Convs.Company);
        Frames(3);
        Ok("nothing missed, no line", stream.NewFrom is null);
        w.Open(Convs.Alerts);
        Frames(2);
        Say(XivChatType.FreeCompany, Hale, "home one");
        Say(XivChatType.Say, Juno, "home two");
        w.Open(Convs.Home);
        Frames(3);
        Ok("Home has one line, at the first of them", stream.NewFrom?.Text == "home one", stream.NewFrom?.Text);

        var emotes = Svc.Data.GetExcelSheet<Emote>();
        var wave = emotes.First(e => e.TextCommand.ValueNullable?.Command.ExtractText() == "/wave");
        var hug = emotes.First(e => e.TextCommand.ValueNullable?.Command.ExtractText() == "/hug");
        w.Open(Convs.Near);
        Park();
        ChatMessage Last() => plugin.Store.Get(Convs.Near)[^1];
        GameLog(wave.LogMessageTargeted.RowId, Hale, Me);
        Say(XivChatType.StandardEmote, Hale, "Hale Winter waves to you.");
        Ok("an emote at you is noticed", Last().EmoteAtMe == wave.RowId, Last().EmoteAtMe);
        var waved = Last();
        Say(XivChatType.StandardEmote, Juno, "Juno Farrow gives you a big hug.");
        GameLog(hug.LogMessageTargeted.RowId, Juno, Me);
        Ok("also the other way round", Last().EmoteAtMe == hug.RowId, Last().EmoteAtMe);
        GameLog(wave.LogMessageTargeted.RowId, Miri, Juno);
        Say(XivChatType.StandardEmote, Miri, "Miri Ashdown waves to Juno Farrow.");
        Ok("not one for someone else", Last().EmoteAtMe == 0);
        GameLog(wave.LogMessageTargeted.RowId, Miri, Me, 56);
        Say(XivChatType.StandardEmote, Miri, "Miri Ashdown waves to Wren Halloway.");
        Ok("nor for your namesake elsewhere", Last().EmoteAtMe == 0);
        GameLog(wave.LogMessageTargeted.RowId, Corin, Me);
        Say(XivChatType.CustomEmote, Hale, "gives ear wiggles to Juno Farrow.");
        Say(XivChatType.CustomEmote, "Wren Halloway", "hides behind a chocobo.");
        Frames(4);
        var acts = Paint.Letters();
        Ok(
            "a custom emote starts with who did it",
            acts.Contains("HaleWinter")
                && acts.IndexOf("givesearwiggles") is > 0 and var ears
                && acts[..ears].TrimEnd().EndsWith("HaleWinter"),
            acts
        );
        Ok("your own as well", acts.Contains("WrenHallowayhidesbehind"), acts);
        Shot("37-custom-emote");
        Say(XivChatType.StandardEmote, Corin, "Corin Bly waves to you.");
        Ok("no button once they've gone", Last().EmoteAtMe > 0 && plugin.EmoteBack.For(Last()) is null);
        Ok("a button for those who are here", plugin.EmoteBack.For(waved)?.Command == "/wave", plugin.EmoteBack.For(waved)?.Command);
        Shot("37-emote-back");
        var (sentBefore, spot) = (sent.Count, FindButton("back"));
        Ok("nothing is sent by itself", aimed.Count == 0);
        Ok("the button is on screen", spot is not null);
        if (spot is { } p)
        {
            io.AddMousePosEvent(p.X, p.Y);
            Frames(2);
            Shot("37b-emote-tip");
            ClickOn(p.X, p.Y);
            Frames(3);
        }
        Ok(
            "one click targets them and does it back once",
            aimed.Count == 1 && sent.Count == sentBefore + 1 && raw is "/wave" or "/hug",
            $"{aimed.Count} {sent.Count - sentBefore} {raw}"
        );
        Ok(
            "then the button is gone",
            new[] { waved }.Concat(plugin.Store.Get(Convs.Near)).Count(m => m.EmoteAtMe > 0 && m.Name != Corin) < 3
        );
        Park();

        SeString Link(string before, uint item, string after) =>
            new SeStringBuilder()
                .AddText(before)
                .Add(new Dalamud.Game.Text.SeStringHandling.Payloads.ItemPayload(item, false))
                .AddText(Svc.Data.GetExcelSheet<Item>().GetRow(item).Name.ExtractText())
                .Add(Dalamud.Game.Text.SeStringHandling.Payloads.RawPayload.LinkTerminator)
                .AddText(after)
                .Build();
        w.Open(Convs.Log);
        Park();
        Say(XivChatType.SystemMessage, "", "The duty has ended.");
        Say(XivChatType.LootNotice, "", Link("You obtain a ", 5106, "."));
        Say(XivChatType.LootNotice, "", Link("You obtain 3 ", 5111, "."));
        Frames(2);
        Ok("two stay as they are", !See().Contains("Obtained"));
        Say(XivChatType.LootNotice, "", "You obtain 1,250 gil.");
        Say(XivChatType.Progress, "", "You gain 12,000 (+50%) experience points.");
        Say(XivChatType.Progress, "", "You gain 1,500 Paladin experience points.");
        Say(XivChatType.Gathering, "", Link("You obtain ", 5106, "."));
        Ok(
            "more become one line",
            See().Contains("Obtained5items") && Paint.Letters().Contains("1,250gil") && Paint.Letters().Contains("13,500EXP"),
            Paint.Letters().Split('\n').FirstOrDefault(l => l.Contains("Obtained"))
        );
        Say(XivChatType.SystemMessage, "", "Hale Winter has left the party.");
        Say(XivChatType.LootNotice, "", "Juno Farrow obtains a rare minion.");
        Shot("38-tidy");
        var haulAt = LineOf("Obtained");
        ClickOn(haulAt.X + 20, haulAt.Y + 8);
        Frames(3);
        Ok("a click shows them all", See().Contains("showless") && Paint.Letters().Contains("Paladin"));
        Shot("38b-tidy-open");
        haulAt = LineOf("Obtained");
        ClickOn(haulAt.X + 20, haulAt.Y + 8);
        Frames(3);
        Ok("and another puts them away", !See().Contains("Paladin"));
        w.Search.Start("obtain");
        Frames(4);
        Ok("a search still finds each one", See().Contains("1,250gil.") && !Paint.Letters().Contains("Obtained5"));
        config.TidyLog = false;
        w.Open(Convs.Log);
        plugin.Save();
        Frames(3);
        Ok("and it can be off", See().Contains("Paladin"));
        config.TidyLog = true;
        plugin.Save();
        Frames(3);

        w.Open(Convs.Party);
        Park();
        var lines = plugin.Store.Get(Convs.Party).Count;
        string Newest() => plugin.Store.Get(Convs.Party)[^1].Text;
        Tick();
        Tick();
        party = [new(Hale, here, 19)];
        Tick();
        Tick();
        Tick();
        Ok(
            "one line when someone joins",
            plugin.Store.Get(Convs.Party).Count == lines + 1 && Newest().Contains("Hale Winter joined the party"),
            Newest()
        );
        party = [new(Hale, here, 19), new(Juno, here, 24), new(Miri, here, 42)];
        Tick();
        Tick();
        Tick();
        party = [new(Hale, here, 19), new(Miri, here, 42)];
        Tick();
        Tick();
        Tick();
        Ok("and when someone leaves", Newest().Contains("Juno Farrow left the party"), Newest());
        party = null;
        Tick();
        Tick();
        party = [new(Hale, here, 19), new(Miri, here, 42)];
        Tick();
        Tick();
        Tick();
        Ok(
            "a loading screen changes nothing",
            plugin.Store.Get(Convs.Party).Count == lines + 3,
            plugin.Store.Get(Convs.Party).Count - lines
        );
        Ok("no unread mark or preview for it", plugin.Store.Unread(Convs.Party) == 0 && plugin.Previews.Up == 0, plugin.Previews.Up);
        Shot("39-party-changes");
        plugin.HideNames(true);
        Frames(3);
        Ok("names in them can be hidden", See() is var covered && !covered.Contains("Farrow") && !covered.Contains("Miri"));
        plugin.HideNames(false);
        party = [];
        Tick();
        Tick();
        Tick();
        Ok("leaving it yourself is one line", Newest() == "You're no longer in a party", Newest());

        w.Open(Convs.Near);
        Park();
        var clock3 = DateTime.Now;
        var clockWas = plugin.Previews.Now;
        plugin.Previews.Now = () => clock3;
        void Poll()
        {
            typeof(Calls).GetField("next", Any)!.SetValue(plugin.Calls, default(DateTime));
            Frames(2);
        }
        var row = Svc
            .Data.GetExcelSheet<ContentFinderCondition>()
            .First(c => c.Name.ExtractText().StartsWith("the ", StringComparison.Ordinal));
        duty2 = (true, false);
        onPop!.DynamicInvoke(row);
        Poll();
        Ok(
            "a duty that is ready shows",
            plugin.Previews.Rings("duty") && See().Contains("Dutyready:The"),
            Paint.Letters().Split('\n').FirstOrDefault(l => l.Contains("Duty"))
        );
        Say(XivChatType.TellIncoming, Miri, "are you coming?");
        GameLog(3791, Hale);
        replies = [(Me, Calls.Answer.Ready), (Hale, Calls.Answer.Ready), (Juno, Calls.Answer.Waiting), (Miri, Calls.Answer.Waiting)];
        Poll();
        Ok("a ready check counts along", See().Contains("Readycheck:2of4"));
        replies[2] = (Juno, Calls.Answer.Ready);
        Poll();
        Ok("as people answer", See().Contains("3of4"));
        Shot("41-calls");
        replies[3] = (Miri, Calls.Answer.NotReady);
        GameLog(3794);
        Poll();
        Ok("then says who isn't ready", See().Contains("Notready:Miri"));
        Shot("41b-not-ready");
        clock3 = clock3.AddSeconds(9);
        Frames(3);
        Ok("and goes by itself", !plugin.Previews.Rings("ready") && plugin.Previews.Rings("duty"));
        duty2 = (true, true);
        Poll();
        Ok("going in clears the duty", !plugin.Previews.Rings("duty"));
        duty2 = (true, false);
        onPop.DynamicInvoke(row);
        Poll();
        duty2 = (false, false);
        Poll();
        Ok("so does withdrawing", !plugin.Previews.Rings("duty"));
        config.Previews = false;
        onPop.DynamicInvoke(row);
        Frames(3);
        Ok("works with other previews off", See().Contains("Dutyready"));
        plugin.Previews.Silence("duty");
        config.CallPreviews = false;
        onPop.DynamicInvoke(row);
        GameLog(3790);
        Ok("and can be off itself", !plugin.Previews.Rings("duty") && !plugin.Previews.Rings("ready"));
        (config.Previews, config.CallPreviews) = (true, true);
        plugin.Previews.Now = clockWas;
        plugin.Previews.Seen(Convs.Tell(Miri, here));

        Say(XivChatType.TellIncoming, Juno, "a very private thing");
        Frames(3);
        w.Open(Convs.Tell(Juno, here));
        Frames(3);
        Ok("the tell is there", See().Contains("privatething"));
        config.HideTells = true;
        plugin.Save();
        Frames(2);
        Ok("nothing changes while names show", See().Contains("privatething"));
        plugin.HideNames(true);
        Frames(3);
        Ok("hiding names leaves the tell tab", w.View == Convs.Home, w.View);
        var rail = ((IEnumerable<string>)typeof(Murmur.UI.ChatWindow).GetMethod("Rail", Any)!.Invoke(w, null)!).ToList();
        Ok("and takes tell tabs away", !rail.Any(Convs.IsTell), string.Join(",", rail));
        Say(XivChatType.TellIncoming, Juno, "another private one");
        Frames(3);
        Ok("no preview for a tell", plugin.Previews.Up == 0 && !See().Contains("privateone"), plugin.Previews.Up);
        w.ShowOnly(Juno, here);
        Frames(3);
        Ok("nor among one player's messages", !See().Contains("private"));
        w.Search.Close();
        w.Search.Start("private");
        Frames(4);
        Ok("nor in a search", !See().Contains("privatething") && !Paint.Letters().Contains("privateone"));
        w.Open(Convs.Home);
        Park();
        Shot("42-hidden-tells");
        plugin.HideNames(false);
        config.HideTells = false;
        plugin.Save();
        Frames(3);
        Ok(
            "afterwards the new one waits as unread",
            plugin.Store.Unread(Convs.Tell(Juno, here)) == 1,
            plugin.Store.Unread(Convs.Tell(Juno, here))
        );
        w.Open(Convs.Tell(Juno, here));
        Frames(3);
        Ok("and is still there", See().Contains("privateone"));

        w.Open(Convs.Party);
        Park();
        Say(XivChatType.Party, Hale, "who brought the snacks :pizza:");
        Say(XivChatType.Party, Juno, "Hale did, last time");
        Say(XivChatType.Party, Me, "and they were great");
        Say(XivChatType.Party, Miri, "leave this one out");
        Frames(4);
        void Choose(string what)
        {
            var line = LineOf(what);
            ClickOn(line.X + 10, line.Y + 8, 1);
            Frames(3);
            Inside("Copy");
            var menu = LineOf("Asapicture");
            ClickOn(menu.X + 10, menu.Y + 8);
            Frames(3);
        }

        Choose("whobroughtthesnacks");
        Ok("the menu starts picking", stream.Choosing && stream.Chosen == 1, stream.Chosen);
        var third = LineOf("andtheyweregreat");
        io.AddKeyEvent(ImGuiKey.ModShift, true);
        io.AddKeyEvent(ImGuiKey.LeftShift, true);
        Frames(1);
        ClickOn(third.X + 10, third.Y + 8);
        io.AddKeyEvent(ImGuiKey.ModShift, false);
        io.AddKeyEvent(ImGuiKey.LeftShift, false);
        Frames(2);
        Ok("Shift picks all between", stream.Chosen == 3, stream.Chosen);
        var out2 = LineOf("leavethisoneout");
        ClickOn(out2.X + 10, out2.Y + 8);
        Ok("a click adds one", stream.Chosen == 4, stream.Chosen);
        ClickOn(out2.X + 10, out2.Y + 8);
        Ok("and takes it away again", stream.Chosen == 3, stream.Chosen);
        Shot("40-choosing");
        var barAt = FindButton("done");
        Ok("there is a Copy button", barAt is not null);
        if (barAt is { } b1)
            ClickOn(b1.X, b1.Y);
        Ok(
            "the picture has only those",
            pictures is [var one]
                && one.Contains("snacks")
                && one.Contains("lasttime")
                && one.Contains("great")
                && one.Contains("Hale")
                && !one.Contains("leavethis"),
            pictures.LastOrDefault()
        );
        Ok("and says so", !stream.Choosing && See().Contains("Copied"));
        Shot("40b-copied");
        Choose("whobroughtthesnacks");
        third = LineOf("Haledid");
        ClickOn(third.X + 10, third.Y + 8);
        if (FindButton("cover") is { } b2)
            ClickOn(b2.X, b2.Y);
        if (FindButton("done") is { } b3)
            ClickOn(b3.X, b3.Y);
        Ok(
            "names can be covered in it",
            pictures.Count == 2 && pictures[1].Contains("snacks") && !pictures[1].Contains("Hale") && !pictures[1].Contains("Juno"),
            pictures.LastOrDefault()
        );
        Ok("while the chat still shows them", !Murmur.UI.Names.Mask.On && See().Contains("Hale"));
        Choose("whobroughtthesnacks");
        if (FindButton("stop") is { } b4)
            ClickOn(b4.X, b4.Y);
        Ok("it can be called off", !stream.Choosing && pictures.Count == 2);
        var told = "";
        plugin.Picture.Take([], false, 400, false, s => told = s);
        Ok("messages that are gone make no picture", told == "Those messages are gone" && pictures.Count == 2, told);
        plugin.HideNames(true);
        plugin.Store.Add(
            new ChatMessage
            {
                Time = DateTime.Now,
                Type = XivChatType.Party,
                Conv = Convs.Party,
                Name = Hale,
                World = here,
                Body = "brokenone"u8.ToArray(),
                Text = "brokenone",
                Fighters = [default],
            }
        );
        Say(XivChatType.Party, Juno, "aftertheother");
        Frames(5);
        Ok("a broken message shows as plain text", See().Contains("brokenone") && !See().Contains("Hale"), See());
        Ok("and the next one as always", See().Split("aftertheother").Length == 2);
        plugin.HideNames(false);
        Frames(3);
        Choose("whobroughtthesnacks");
        w.Open(Convs.Near);
        Frames(3);
        Ok("and ends when you go elsewhere", !stream.Choosing);

        config.TakeKeys = true;
        w.Open(Convs.Near);
        w.Focus(null, "");
        Frames(3);
        Clear();
        Press(ImGuiKey.Escape);
        Park();
        posing = true;
        Frames(4);
        Ok("nothing shows in group pose", Paint.Letters().Trim().Length == 0, Paint.Letters().Trim());
        Ok("but Enter is still ours", plugin.TakesInput);
        Say(XivChatType.Say, Hale, "said during the pose");
        Frames(2);
        w.Focus(null, "");
        Frames(4);
        Ok("it brings the chat up, ready to type", w.Input.Active && See().Contains("duringthepose"));
        Type("hi from gpose");
        Press(ImGuiKey.Enter);
        Ok("and sends", raw.EndsWith("hi from gpose"), raw);
        for (var until = DateTime.Now.AddSeconds(2.3); DateTime.Now < until; )
            Frames(1);
        Ok("it stays while you're in the box", plugin.Window.CanFocus);
        Press(ImGuiKey.Escape);
        Park();
        for (var until = DateTime.Now.AddSeconds(2.8); DateTime.Now < until; )
            Frames(1);
        Ok("then keeps out of the picture again", Paint.Letters().Trim().Length == 0 && plugin.TakesInput);
        config.ShowInGpose = true;
        Frames(3);
        Ok("or always shows if you like", Paint.Letters().Contains("duringthepose"));
        config.ShowInGpose = false;
        TestHiding();
        posing = false;
        Frames(3);
        Ok("and is back after the pose", Paint.Letters().Contains("duringthepose"));
        config.TakeKeys = false;

        plugin.Settings.IsOpen = true;
        Frames(4);
        Park();
        Shot("43-look");
        SettingsPage("Messages");
        Shot("43b-chat");
        plugin.Settings.IsOpen = false;
        Frames(2);
        config.SaveHistory = true;
    }

    private Vector2? FindButton(string id)
    {
        Frames(2);
        if (id == "back")
        {
            if (Paint.Find("wavestoyou") is not { } line)
                return null;
            for (var x = line.X + 60; x < line.X + 260; x += 5)
            {
                ImGui.GetIO().AddMousePosEvent(x, line.Y + 9);
                Frames(2);
                if (Paint.Letters().Contains("backat"))
                    return new Vector2(x + 5, line.Y + 9);
            }

            return null;
        }

        if (Paint.Find("Copy") is not { } copy)
            return null;
        return copy
            + new Vector2(
                id switch
                {
                    "cover" => -23,
                    "stop" => 55,
                    _ => 12,
                },
                9
            );
    }

    private Vector2 LineOf(string letters)
    {
        Frames(2);
        return Paint.Find(letters) ?? new Vector2(5, 5);
    }
}
