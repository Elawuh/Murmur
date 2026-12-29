using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestPlaces()
    {
        const string Main = "Murmur###MurmurMain";
        var (w, config, io) = (plugin.Window, plugin.Config, ImGui.GetIO());
        var home = new Vector2(20, 220);
        var hide = w.GetType().GetMethod("Tuck", Any)!;
        Vector2 Pos(string name) => ImGuiP.FindWindowByName(name).Pos;

        void DragBubble(Vector2 by)
        {
            var from = plugin.Bubble.At + new Vector2(17, 25);
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 10; i++)
            {
                io.AddMousePosEvent(from.X + (by.X * i / 10), from.Y + (by.Y * i / 10));
                Frames(1);
            }
            io.AddMouseButtonEvent(0, false);
            Frames(4);
        }

        void Hide()
        {
            hide.Invoke(w, null);
            Frames(4);
        }

        ImGui.SetWindowPos(Main, home);
        ImGui.SetWindowSize(Main, new Vector2(400, 285));
        config.BubbleAt = null;
        Frames(4);
        Hide();
        var corner = plugin.Bubble.At;
        Ok("places: the bubble starts at the corner of the chat", w.Tucked && corner == home + new Vector2(0, 285 - Bubble.Room.Y), corner);
        DragBubble(new Vector2(300, -150));
        var put = plugin.Bubble.At;
        Ok(
            "places: it can be dragged, without opening the chat",
            w.Tucked && Vector2.Distance(put, corner + new Vector2(300, -150)) < 2,
            put
        );
        ClickOn(put.X + 17, put.Y + 25);
        Frames(3);
        Ok("places: a click still opens the chat, where the chat was", !w.Tucked && w.At == home, w.At);
        ImGui.SetWindowPos(Main, new Vector2(60, 180));
        Frames(4);
        Hide();
        Ok("places: moving the chat leaves the bubble alone", plugin.Bubble.At == put, plugin.Bubble.At);
        config.Locked = true;
        DragBubble(new Vector2(40, 40));
        Ok("places: a locked one stays", w.Tucked && plugin.Bubble.At == put, plugin.Bubble.At);
        config.Locked = false;
        Ok("minimised: nothing is counted at first", w.Missed == 0, w.Missed);
        Say(XivChatType.Say, "Hale Winter", "anyone home?");
        Say(XivChatType.Say, "Hale Winter", "hello?");
        Say(XivChatType.Say, plugin.PlayerName, "me");
        Say(XivChatType.TellIncoming, "Miri Ashdown", "hi");
        Frames(4);
        Shot("k0-minimised-home");
        Ok("minimised: Home counts what others say, not tells", w.Missed == 2, w.Missed);
        config.CountHome = false;
        Frames(2);
        Shot("k1-minimised-tells-only");
        config.CountHome = true;
        w.Untuck();
        Frames(4);
        Hide();
        Ok("minimised: and starts again the next time", w.Missed == 0, w.Missed);
        w.Untuck();
        Frames(4);

        // A second monitor to the right of the game.
        var was = Screens.Monitors;
        Screens.Monitors = () => [(Vector2.Zero, new Vector2(W, H)), (new Vector2(W, 0), new Vector2(1600, 900))];
        ImGui.SetWindowPos(Main, new Vector2(W + 200, 120));
        Frames(4);
        var side = Pos("###MurmurSide");
        Ok("places: outside the game the side tabs stay with the chat", w.At.X > W - 40 && side.X == w.At.X + w.Width, $"{w.At} {side}");
        Screens.Monitors = () => [];
        Frames(3);
        Ok("places: with no such monitor they stay in the game", Pos("###MurmurSide").X < W, Pos("###MurmurSide"));
        Screens.Monitors = was;

        w.TogglePop(Convs.Party);
        Frames(4);
        var pop = $"Murmur###MurmurPop{config.Docks.First(d => d.Find(Convs.Party) is not null).Id}";
        ImGui.SetWindowPos(pop, new Vector2(W - 25, H - 25));
        ImGui.SetWindowSize(Main, new Vector2(400, 1500));
        config.BubbleAt = new Vector2(9000, 9000);
        plugin.Settings.IsOpen = true;
        Frames(4);
        ImGui.SetWindowPos("x###MurmurSettings", new Vector2(W - 25, H - 25));
        Frames(3);
        typeof(Murmur.Plugin).GetMethod("OnCommand", Any)!.Invoke(plugin, ["reset"]);
        Frames(4);
        Shot("85-reset");
        bool Inside(string name) =>
            ImGuiP.FindWindowByName(name) is var x && x.Pos.X >= 0 && x.Pos.Y >= 0 && x.Pos.X + x.Size.X <= W && x.Pos.Y + x.Size.Y <= H;
        Ok("reset: the chat fits on the screen again", Inside(Main), $"{w.At} {w.Width} {w.Height}");
        Ok("reset: so do popouts", Inside(pop), Pos(pop));
        Ok("reset: settings as well", Pos("x###MurmurSettings") is { X: < 300, Y: < 300 }, Pos("x###MurmurSettings"));
        Ok("reset: the bubble goes back to its corner", config.BubbleAt is null);
        var at = w.At;
        ImGui.SetWindowPos(Main, at + new Vector2(30, 0));
        Frames(3);
        Ok("reset: nothing is held there", w.At == at + new Vector2(30, 0), w.At);
        plugin.Settings.IsOpen = false;
        w.TogglePop(Convs.Party);
        ImGui.SetWindowPos(Main, home);
        ImGui.SetWindowSize(Main, new Vector2(400, 285));
        Frames(4);
    }
}
