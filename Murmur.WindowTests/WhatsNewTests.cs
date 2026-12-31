using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Game;

public sealed unsafe partial class WindowTests
{
    private int lettersBuilt;
    private Task lettersDone = Task.CompletedTask;

    private void TestLetters()
    {
        foreach (var (name, sample) in samples)
            Ok($"letters: {name}", ImGui.GetFont().FindGlyphNoFallback(sample) is not null);
        plugin.Store.Clear();
        plugin.Window.Open(Convs.Near);
        foreach (
            var line in new[]
            {
                "Thai สวัสดี ไปกินข้าวกัน, Lao ສະບາຍດີ, Khmer សួស្តី",
                "Polish zażółć, Turkish ağaç, Vietnamese tiếng Việt, Greek Καλημέρα ώρα",
                "Ukrainian ґанок їжак, Armenian Բարեւ, Georgian გამარჯობა",
                "Hebrew שלום, Arabic مرحبا بالعالم",
                "Hindi नमस्ते, Bengali নমস্কার, Tamil வணக்கம், Telugu నమస్కారం, Sinhala ආයුබෝවන්",
                "Burmese မင်္ဂလာပါ, Amharic ሰላም, Tibetan ༺ ༻",
                "Signs ❥ ✿ ☾ ➳ ⌛ ⟡ ⠿ ᴛɪɴʏ",
            }
        )
            Say(Dalamud.Game.Text.XivChatType.Say, "Juno Farrow", line);
        ImGui.SetWindowPos(plugin.Window.WindowName, new Vector2(20, 60));
        ImGui.SetWindowSize(plugin.Window.WindowName, new Vector2(700, 440));
        Frames(6);
        Shot("88-letters");
        var (made, built) = (plugin.Fonts, lettersBuilt);
        plugin.Config.Letters.Clear();
        Say(Dalamud.Game.Text.XivChatType.Say, "Juno Farrow", "안녕하세요");
        Frames(4);
        Ok(
            "letters: Korean is loaded once someone writes in it, and the ones there stay in use",
            lettersBuilt == built + 1 && ReferenceEquals(made, plugin.Fonts),
            lettersBuilt - built
        );
        Ok("letters: and is remembered for the next time", plugin.Config.Letters is ["Korean"], string.Join(", ", plugin.Config.Letters));
        Say(Dalamud.Game.Text.XivChatType.Say, "Juno Farrow", "안녕");
        Say(Dalamud.Game.Text.XivChatType.Say, "Juno Farrow", "สวัสดี hello");
        Frames(4);
        Ok("letters: only the first time, and not for other text", lettersBuilt == built + 1, lettersBuilt - built);

        // While they are being loaded, what else is needed waits, and then goes in one go.
        var loading = new TaskCompletionSource();
        lettersDone = loading.Task;
        foreach (var line in new[] { "你们好吗", "謝謝你們", "a rare one 㐂", "and another 龘", "again 㐂龘" })
        {
            Say(Dalamud.Game.Text.XivChatType.Say, "Juno Farrow", line);
            Frames(3);
        }

        Ok("letters: one load at a time", lettersBuilt == built + 2, lettersBuilt - built);
        lettersDone = Task.CompletedTask;
        loading.SetResult();
        Frames(5);
        Ok("letters: the rest follows together, once", lettersBuilt == built + 3, lettersBuilt - built);
        Ok(
            "letters: both kinds of Chinese are remembered",
            plugin.Config.Letters is ["Korean", "Chinese", "Traditional Chinese"],
            string.Join(", ", plugin.Config.Letters)
        );
        ImGui.SetWindowPos(plugin.Window.WindowName, new Vector2(20, 220));
        ImGui.SetWindowSize(plugin.Window.WindowName, new Vector2(400, 285));
        plugin.Store.Clear();
        plugin.Window.Open(Convs.Home);
        Frames(2);
    }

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
        var last = news.Changes[^1][2..].Replace(" ", "");
        last = last[..Math.Min(12, last.Length)];
        Ok("what's new: every line shows", seen.Contains("Updatedto" + news.Version) && seen.Contains(last), seen);
        Shot("89-whats-new");
        plugin.Store.Clear();
        w.Open(Convs.Home);
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 220));
        ImGui.SetWindowSize(w.WindowName, new Vector2(400, 285));
        Frames(2);
    }
}
