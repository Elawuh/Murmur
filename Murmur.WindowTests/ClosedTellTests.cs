using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.Store;

public sealed unsafe partial class WindowTests
{
    // What is closed stays closed, until someone writes there again or it is opened.
    private void TestClosedTells()
    {
        var (w, store, c, here) = (plugin.Window, plugin.Store, plugin.Config, plugin.HomeWorld);
        var juno = Convs.Tell("Juno Farrow", here);
        bool There() => store.Tells.Contains(juno) || c.Popouts.Contains(juno);
        void Start()
        {
            store.Clear();
            store.Closed.Clear();
            c.Popouts.Clear();
            plugin.SyncPopouts();
            w.Open(Convs.Home);
            Frames(3);
        }

        ChatMessage Saved(DateTime time, bool mine = false, string text = "good night") =>
            new()
            {
                Time = time,
                Type = mine ? XivChatType.TellOutgoing : XivChatType.TellIncoming,
                Conv = juno,
                Name = mine ? plugin.PlayerName : "Juno Farrow",
                World = here,
                Mine = mine,
                Body = [],
                Text = text,
                Old = true,
            };
        // What loading Murmur again does, after an update as well.
        void Again(params ChatMessage[] saved)
        {
            store.Clear();
            foreach (var m in saved)
                store.Add(m);
            Frames(3);
        }

        Start();
        ImGui.SetWindowPos(w.WindowName, new System.Numerics.Vector2(20, 220));
        ImGui.SetWindowSize(w.WindowName, new System.Numerics.Vector2(400, 285));
        Say(XivChatType.TellIncoming, "Juno Farrow", "good night");
        w.Open(juno);
        Frames(4);
        for (var y = 238; y < 450 && !Paint.Letters().Contains("Removefromthelist"); y += 28)
        {
            Press(ImGuiKey.Escape);
            Frames(3);
            ClickOn(38, y, 1);
            Frames(4);
        }

        Shot("88b-tell-menu");
        var remove = LineOf("Removefromthelist");
        ClickOn(remove.X + 6, remove.Y + 6);
        Frames(4);
        Ok("closed tells: closed from the main window", !There() && w.View == Convs.Home, $"{There()} {w.View}");
        Again(Saved(DateTime.Now.AddMinutes(-1)));
        Ok("closed tells: and it stays that way after an update", !There());

        // The server's clock is ahead of this computer's.
        Start();
        store.Add(Saved(DateTime.Now.AddSeconds(40)));
        var said = store.Get(juno)[^1].Time;
        store.HideTell(juno, DateTime.Now);
        Again(Saved(said));
        Ok("closed tells: also when the clocks differ", !There());
        Again(Saved(said), Saved(said.AddMinutes(5)));
        Ok("closed tells: but not when something was said since", There());

        // What was sent just before arrives a moment after it was closed.
        foreach (var popped in new[] { false, true })
        {
            Start();
            c.TellWindow = popped;
            Say(XivChatType.TellIncoming, "Juno Farrow", "good night");
            Frames(4);
            w.ClosePop(juno);
            Frames(3);
            Say(XivChatType.TellOutgoing, "Juno Farrow", "sleep well");
            Frames(4);
            Ok($"closed tells: your own last words don't open it again, popout {popped}", !There(), string.Join(" ", c.Popouts));
            var last = store.Get(juno)[^1].Time;
            Again(Saved(last.AddMinutes(-1)), Saved(last, true));
            Ok($"closed tells: nor later on, popout {popped}", !There());
            Say(XivChatType.TellIncoming, "Juno Farrow", "one more thing");
            Frames(4);
            Ok($"closed tells: an answer does, popout {popped}", There());
        }

        c.TellWindow = false;
        Start();
        Say(XivChatType.TellIncoming, "Juno Farrow", "gute Nacht");
        Frames(3);
        w.ClosePop(juno);
        Frames(3);
        store.Add(
            new ChatMessage
            {
                Time = DateTime.Now,
                Type = XivChatType.TellIncoming,
                Conv = juno,
                Body = [],
                Text = $"[Babel] [Tell] Juno Farrow@{here}: good night",
                Quiet = true,
            }
        );
        Ok("closed tells: a late translation doesn't open it", !There());

        // Closing twice, before its window is gone.
        Start();
        c.TellWindow = true;
        Say(XivChatType.TellIncoming, "Juno Farrow", "good night");
        Frames(4);
        w.ClosePop(juno);
        w.ClosePop(juno);
        Frames(4);
        Ok("closed tells: closing twice closes it", !There(), string.Join(" ", c.Popouts));
        c.TellWindow = false;

        Start();
        Say(XivChatType.TellIncoming, "Juno Farrow", "good night");
        Ok("closed tells: the last tell, for Enter", store.LastTell(DateTime.Now.AddHours(-1)) == juno);
        w.ClosePop(juno);
        Ok("closed tells: not once it's closed", store.LastTell(DateTime.Now.AddHours(-1)) is null);
        Start();
    }
}
