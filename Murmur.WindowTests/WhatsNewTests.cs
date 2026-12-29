using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    private void TestWhatsNew()
    {
        var w = plugin.Window;
        plugin.Store.Clear();
        var c = plugin.Config;
        var news = WhatsNew.Read();
        void Say() => plugin.GetType().GetMethod("SayWhatsNew", Any)!.Invoke(plugin, []);
        int Count() => plugin.Store.Get(Convs.Alerts).Count;

        Ok(
            "what's new: it is about this version",
            news.Version == typeof(Murmur.Plugin).Assembly.GetName().Version!.ToString(3),
            news.Version
        );
        (c.LastVersion, c.UpdateNotes, c.Welcome) = ("0.1.0", true, false);
        Say();
        Ok("what's new: said in Alerts after an update", Count() == 1 && c.LastVersion == news.Version, Count());
        Say();
        Ok("what's new: only once", Count() == 1, Count());
        (c.LastVersion, c.UpdateNotes) = ("0.1.0", false);
        Say();
        Ok("what's new: not when that is off", Count() == 1 && c.LastVersion == news.Version, Count());
        (c.LastVersion, c.UpdateNotes, c.Welcome) = ("", true, true);
        Say();
        Ok("what's new: nor to someone new", Count() == 1, Count());
        c.Welcome = false;

        w.Open(Convs.Alerts);
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 20));
        ImGui.SetWindowSize(w.WindowName, new Vector2(460, 520));
        Frames(6);
        var seen = Paint.Letters();
        var last = new string(news.Changes[^1][2..].Where(char.IsLetter).Take(12).ToArray());
        Ok("what's new: every line shows", seen.Contains("Updatedto" + news.Version) && seen.Contains(last), seen);
        Shot("89-whats-new");
        plugin.Store.Clear();
        w.Open(Convs.Home);
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 220));
        ImGui.SetWindowSize(w.WindowName, new Vector2(400, 285));
        Frames(2);
    }
}
