using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestReplyButton()
    {
        const string Juno = "Juno Farrow";
        var (w, io) = (plugin.Window, ImGui.GetIO());

        Vector2? Button(string letters, string tip, float below = -5)
        {
            Frames(2);
            if (Paint.Find(letters) is not { } line)
                return null;
            for (var x = line.X + 10; x < line.X + 420; x += 4)
            {
                io.AddMousePosEvent(x, line.Y + 9 + below);
                Frames(2);
                if (Paint.Letters().Contains(tip))
                    return new Vector2(x + 2, line.Y + 9 + below);
            }
            return null;
        }

        plugin.Store.Clear();
        w.Open(Convs.Home);
        w.Input.SetTarget(Target.Say);
        Say(XivChatType.Say, Juno, "in say");
        Say(XivChatType.FreeCompany, Juno, "in the company");
        Say(XivChatType.Shout, Juno, "a shout");
        Say(XivChatType.FreeCompany, "", "Juno Farrow has logged in.");
        Say(XivChatType.TellIncoming, Juno, "a tell for you", 56);
        Frames(4);
        Ok("reply: none where the box already goes", Button("insay", "Replyin") is null);
        Ok("reply: none on the game's own lines", Button("hasloggedin", "Replyin") is null);
        var spot = Button("inthecompany", "ReplyinFreeCompany");
        Ok("reply: a button on a message from elsewhere", spot is not null);
        Shot("83-reply");
        Ok("reply: hovering changes nothing", w.Input.Target == Target.Say, w.Input.Target);
        var line = Paint.Find("inthecompany")!.Value;
        ClickOn(line.X + 4, line.Y + 9);
        Ok("reply: nor does clicking the message itself", w.Input.Target == Target.Say, w.Input.Target);
        spot = Button("inthecompany", "ReplyinFreeCompany");
        ClickOn(spot!.Value.X, spot.Value.Y);
        Ok("reply: the button switches the box", w.Input.Target.Chan == Chan.FreeCompany && w.View == Convs.Home, w.Input.Target);
        Type("hey");
        Ok("reply: and you can type at once", Text() == "hey", Text());
        Clear();
        Ok("reply: then it's gone from that one", Button("inthecompany", "Replyin") is null);
        spot = Button("ashout", "ReplyinShout");
        ClickOn(spot!.Value.X, spot.Value.Y);
        Ok("reply: a shout is answered with a shout", w.Input.Target.Chan == Chan.Shout, w.Input.Target);

        var tabs = plugin.Config.Tabs.ToList();
        var mixed = new CustomTab
        {
            Id = "tab:8",
            Name = "Mixed",
            From = [Convs.Company, Convs.Party, Sources.Tells],
        };
        plugin.Config.Tabs.Add(mixed);
        plugin.TabsChanged();
        w.Open(mixed.Id);
        Frames(4);
        w.Input.SetTarget(new Target(Chan.FreeCompany));
        spot = Button("atellforyou", "ReplytoJunoFarrow");
        Ok("reply: a tell names the player", spot is not null, Paint.Letters());
        if (spot is { } p)
            ClickOn(p.X, p.Y);
        Ok(
            "reply: and goes to them, in the same tab",
            w.Input.Target is { Chan: Chan.Tell, Name: Juno } && w.View == mixed.Id,
            w.Input.Target
        );

        // With a popout of that player's tells open, the main window's button still only changes its own box.
        var tell = Convs.Tell(Juno, w.Input.Target.World);
        w.TogglePop(tell);
        Frames(6);
        w.Open(mixed.Id);
        w.Input.SetTarget(new Target(Chan.FreeCompany));
        ImGui.SetWindowPos($"Murmur###MurmurPop{tell}", new Vector2(460, 20));
        ImGui.SetWindowSize($"Murmur###MurmurPop{tell}", new Vector2(400, 180));
        Frames(4);
        ImGui.SetWindowFocus("Murmur###Murmur");
        plugin.Panels.All[tell].Input.SetText("", 0);
        io.AddMousePosEvent(850, 520);
        Frames(3);
        spot = null;
        for (var y = 250f; y < 440 && spot is null; y += 5)
        for (var x = 150f; x < 410 && spot is null; x += 5)
        {
            io.AddMousePosEvent(x, y);
            Frames(1);
            if (Paint.Letters().Contains("ReplytoJunoFarrow"))
                spot = new Vector2(x + 2, y + 2);
        }
        Ok("reply: the tell's button is in the main window", spot is not null);
        if (spot is { } m)
            ClickOn(m.X, m.Y);
        Ok("reply: a popout elsewhere doesn't take over", w.Input.Target is { Chan: Chan.Tell, Name: Juno }, w.Input.Target);
        Type("mine");
        Ok(
            "reply: you type in the window you clicked in",
            Text() == "mine" && plugin.Panels.All[tell].Input.Text == "",
            Text() + "|" + plugin.Panels.All[tell].Input.Text
        );
        Clear();
        w.TogglePop(tell);
        Frames(4);

        w.TogglePop(mixed.Id);
        Frames(6);
        var name = $"Murmur###MurmurPop{mixed.Id}";
        ImGui.SetWindowPos(name, new Vector2(460, 230));
        ImGui.SetWindowSize(name, new Vector2(400, 220));
        var panel = plugin.Panels.All[mixed.Id];
        panel.Input.SetTarget(new Target(Chan.Party));
        w.Open(Convs.Alerts);
        Frames(4);
        spot = Button("inthecompany", "ReplyinFreeCompany");
        Shot("83c-reply-popout");
        Ok("reply: popouts have it too", spot is not null, Paint.Letters());
        if (spot is { } o)
            ClickOn(o.X, o.Y);
        Ok(
            "reply: and switch only their own box",
            panel.Input.Target.Chan == Chan.FreeCompany && w.Input.Target.Chan != Chan.FreeCompany,
            $"{panel.Input.Target} {w.Input.Target}"
        );

        Vector2? Along(float from, float to, float y, string tip)
        {
            for (var x = from; x < to; x += 5)
            {
                io.AddMousePosEvent(x, y);
                Frames(2);
                if (Paint.Letters().Contains(tip))
                    return new Vector2(x + 3, y);
            }
            return null;
        }
        var dock = plugin.Config.Docks.First(d => d.Find(mixed.Id) is not null);
        if (Along(700, 855, 243, "Showeverybutton") is { } more)
            ClickOn(more.X, more.Y);
        var key = Along(560, 855, 243, "Lockthiswindow");
        Ok("lock: a popout has its own button", key is not null);
        if (key is { } k)
            ClickOn(k.X, k.Y);
        Ok("lock: it locks only that popout", dock.Locked && !plugin.Config.Locked, $"{dock.Locked} {plugin.Config.Locked}");
        Shot("84-locks");
        key = Along(180, 410, 235, "Lockthiswindow");
        Ok("lock: the main window still shows its own as open", key is not null);
        if (key is { } mainKey)
            ClickOn(mainKey.X, mainKey.Y);
        dock.Locked = false;
        Ok("lock: and locks itself", plugin.Config.Locked && !dock.Locked);
        plugin.Config.LockAll(false);

        w.TogglePop(mixed.Id);
        plugin.Config.Tabs.Clear();
        plugin.Config.Tabs.AddRange(tabs);
        plugin.TabsChanged();
        w.Open(Convs.Home);
        Frames(4);
        w.Input.SetTarget(Target.Say);

        // Too wide for the button next to the time: it takes the time's place.
        plugin.Save();
        Say(XivChatType.FreeCompany, Juno, string.Join(' ', Enumerable.Repeat("wide words", 14)));
        Frames(4);
        spot = Button("widewords", "ReplyinFreeCompany");
        Shot("83b-reply-wide");
        Ok("reply: on the corner of a long message", spot is not null);
        if (spot is { } q)
            ClickOn(q.X, q.Y);
        Ok("reply: and takes the click there", w.Input.Target.Chan == Chan.FreeCompany, w.Input.Target);
        plugin.Save();
        w.Input.SetTarget(Target.Say);
        plugin.Store.Clear();
        io.AddMousePosEvent(850, 30);
        Frames(3);
    }
}
