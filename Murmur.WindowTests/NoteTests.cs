using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.Store;

public sealed unsafe partial class WindowTests
{
    // Written in a window of its own, and shown with what is pinned.
    private void TestNotes()
    {
        var (w, c, store, io) = (plugin.Window, plugin.Config, plugin.Store, ImGui.GetIO());
        var before = H;
        H = 900;
        w.UnpinAll();
        store.Clear();
        w.Open(Convs.Home);
        SetSize(new Vector2(20, 400), new Vector2(400, 300));
        Say(XivChatType.Say, "Hale Winter", "stack north, then spread");
        Frames(4);

        void Click(string what, float x = 6)
        {
            var at = LineOf(what);
            ClickOn(at.X + x, at.Y + 8);
            Frames(4);
        }

        void Menu(ChatMessage m, string what)
        {
            w.OpenMessage(m);
            Frames(3);
            Click(what);
        }

        void Write(string text)
        {
            foreach (var ch in text)
                io.AddInputCharacter(ch);
            Frames(3);
        }

        List<string> Pinned() => store.Get(Convs.Pinned).Select(m => m.Text).ToList();
        plugin.Run("note");
        Frames(4);
        Ok("notes: opened with a command", plugin.NoteWindow.IsOpen && Paint.Letters().Contains("Newnote"), Paint.Letters());
        Write("Food runs out at 21:40");
        Press(ImGuiKey.Enter);
        Write("bring :pizza: too");
        Shot("112-note");
        Click("Pinit");
        Frames(6);
        Ok("notes: pinned", Pinned() is ["Food runs out at 21:40\nbring :pizza: too"], string.Join("|", Pinned()));
        Ok(
            "notes: in the window of what is pinned",
            c.Popouts.Contains(Convs.Pinned) && Paint.Letters().Contains("Pinned"),
            Paint.Letters()
        );
        plugin.NoteWindow.IsOpen = false;
        Frames(3);
        var (one, two) = (Paint.Find("Foodruns"), Paint.Find("bring"));
        Ok("notes: with its lines below each other", one is { } a && two is { } b && b.Y > a.Y && Math.Abs(a.X - b.X) < 1, $"{one} {two}");

        w.Pin([store.Get(Convs.Home)[^1]]);
        plugin.Run("note Second alarm at 22:00");
        Frames(8);
        Ok(
            "notes: a command writes one too, above what was said",
            Pinned() is [_, "Second alarm at 22:00", "stack north, then spread"],
            string.Join("|", Pinned())
        );
        Shot("112-notes-pinned");
        Ok("notes: no day or time to them", !Paint.Letters().Contains("Today"), Paint.Letters());

        plugin.NoteWindow.Open();
        Frames(3);
        Write("half written");
        Menu(store.Get(Convs.Pinned)[1], "Edit");
        Ok("notes: one can be changed", Paint.Letters().Contains("Editnote"), Paint.Letters());
        Press(ImGuiKey.End);
        Write(", not later");
        Shot("112-note-edit");
        Click("Save");
        Ok("notes: and is where it was", Pinned() is [_, "Second alarm at 22:00, not later", _], string.Join("|", Pinned()));

        Ok("notes: a new one is still there after that", Paint.Letters().Contains("halfwritten"), Paint.Letters());
        copied.Clear();
        Menu(store.Get(Convs.Pinned)[0], "Copymessage");
        Ok("notes: copied with its lines", copied is ["Food runs out at 21:40\nbring :pizza: too"], string.Join("|", copied));
        Menu(store.Get(Convs.Pinned)[0], "Unpin");
        Ok("notes: unpinned, and kept", Pinned().Count == 2 && c.Notes is [{ Shown: false }, { Shown: true }], string.Join("|", Pinned()));

        // The same as after starting again.
        var saved = Newtonsoft.Json.JsonConvert.SerializeObject(c.Notes);
        var back = Newtonsoft.Json.JsonConvert.DeserializeObject<List<Note>>(saved)!;
        Ok("notes: saved", back.Select(n => (n.Text, n.Shown)).SequenceEqual(c.Notes.Select(n => (n.Text, n.Shown))), saved);
        store.Clear();
        Frames(3);
        Ok("notes: stay when the chat is cleared", Pinned() is ["Second alarm at 22:00, not later"], string.Join("|", Pinned()));

        w.UnpinAll();
        plugin.NoteWindow.Open();
        Frames(4);
        Ok("notes: unpinned with everything else", Pinned().Count == 0 && c.Notes.TrueForAll(n => !n.Shown));
        var row = LineOf("Foodruns");
        ClickOn(row.X - 14, row.Y + 8);
        Frames(6);
        Ok("notes: pinned again from the list", Pinned() is [{ } t] && t.StartsWith("Food"), string.Join("|", Pinned()));
        Click("Foodruns");
        Ok("notes: or opened from there", Paint.Letters().Contains("Editnote"), Paint.Letters());
        Shot("112-note-list");
        var name = plugin.NoteWindow.WindowName;
        var at = ImGuiP.FindWindowByName(name);
        for (var i = 0; i < 2; i++)
        {
            ClickOn(at.Pos.X + at.Size.X - 20, row.Y + 8);
            Frames(3);
            Ok("notes: deleted after asking" + (i == 0 ? "" : " again"), c.Notes.Count == 2 - i, c.Notes.Count);
        }

        Ok("notes: and gone from the window", Pinned().Count == 0);
        plugin.Notes.Remove(c.Notes[0]);
        plugin.NoteWindow.IsOpen = false;
        store.Clear();
        H = before;
        SetSize(new Vector2(20, 220), new Vector2(400, 285));
        Frames(4);
    }
}
