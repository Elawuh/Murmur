using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestFolders()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        plugin.Store.Clear();
        plugin.Store.Closed.Clear();
        c.Popouts.Clear();
        c.Folders.Clear();
        c.TabOrder.Clear();
        plugin.SyncPopouts();
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 120));
        ImGui.SetWindowSize(w.WindowName, new Vector2(400, 420));
        w.Open(Convs.Home);
        Frames(4);
        var middles = (Dictionary<string, float>)typeof(ChatWindow).GetField("middles", Any)!.GetValue(w)!;
        Vector2 Icon(string key) => new(w.At.X + 18, middles[key]);
        string Order() =>
            string.Join(
                " ",
                TabFolders
                    .Rows((IEnumerable<string>)typeof(ChatWindow).GetMethod("Rail", Any)!.Invoke(w, [])!, c.Folders)
                    .Select(r =>
                        r.IsHead
                            ? "["
                            : (
                                r.Folder is null ? ""
                                : r.Hidden ? "-"
                                : "."
                            ) + r.Conv
                    )
            );
        void Drag(Vector2 from, Vector2 to, string? shot = null)
        {
            var io = ImGui.GetIO();
            io.AddMousePosEvent(from.X, from.Y);
            Frames(2);
            io.AddMouseButtonEvent(0, true);
            Frames(2);
            for (var i = 1; i <= 12; i++)
            {
                var p = Vector2.Lerp(from, to, i / 12f);
                io.AddMousePosEvent(p.X, p.Y);
                Frames(1);
            }

            Frames(3);
            if (shot is not null)
                Shot(shot);
            io.AddMouseButtonEvent(0, false);
            Frames(4);
        }

        var before = Order();
        ClickOn(Icon(Convs.Company).X, Icon(Convs.Company).Y, 1);
        Frames(3);
        var item = LineOf("Folder");
        ClickOn(item.X + 6, item.Y + 8);
        Frames(4);
        var box = LineOf("Newfolder");
        ClickOn(box.X + 8, box.Y + 8);
        Frames(2);
        Paste("Raid");
        Shot("9a-folder-menu");
        Press(ImGuiKey.Enter);
        Frames(5);
        ImGuiP.ClosePopupToLevel(0, false);
        Frames(3);
        Ok("folders: made from a tab's menu", c.Folders is [{ Name: "Raid" }] && c.Folders[0].Tabs.SequenceEqual([Convs.Company]), Order());
        if (c.Folders.Count == 0)
            return;
        var folder = c.Folders[0];
        Ok("folders: where the tab was", Order() == before.Replace(Convs.Company, "[ ." + Convs.Company), Order());

        Drag(Icon(Convs.Party), Icon(folder.Key()) + new Vector2(0, 2));
        Ok("folders: a tab can be dragged in", folder.Tabs.Contains(Convs.Party) && folder.Tabs.Count == 2, Order());
        w.Open(Convs.Alerts);
        Say(XivChatType.Party, "Juno Farrow", "pull in five");
        Say(XivChatType.FreeCompany, "Sela Marsh", "hi all");
        Frames(4);
        Shot("9b-folder-open");
        ClickOn(Icon(folder.Key()).X, Icon(folder.Key()).Y);
        Frames(3);
        ImGui.GetIO().AddMousePosEvent(700, 40);
        Frames(3);
        Shot("9b2-folder-view");
        Ok("folders: a click shows all its chats", w.View == folder.Key() && !folder.Folded, w.View);
        string All() => string.Join(" | ", plugin.Store.Get(folder.Key()).Select(m => m.Text));
        Ok("folders: with what was said in each", All() == "pull in five | hi all", All());
        Ok("folders: which is read then", plugin.Unseen(Convs.Party) + plugin.Unseen(Convs.Company) == 0);
        Say(XivChatType.Party, "Juno Farrow", "new one");
        Say(XivChatType.Say, "Juno Farrow", "not in it");
        Frames(4);
        Ok("folders: and what comes in", All() == "pull in five | hi all | new one", All());
        w.Input.SetTarget(new Target(Chan.Party));
        w.Open(Convs.Alerts);
        w.Open(folder.Key());
        Ok("folders: writing goes where it did", w.Input.Target.Chan == Chan.Party, w.Input.Target);
        folder.Tabs.Remove(Convs.Company);
        plugin.Save();
        Ok("folders: without a tab that left it", All() == "pull in five | new one", All());
        folder.Tabs.Add(Convs.Company);
        plugin.Save();
        w.Open(Convs.Alerts);
        Say(XivChatType.Party, "Juno Farrow", "pull in five");
        Say(XivChatType.FreeCompany, "Sela Marsh", "hi all");
        Frames(4);
        ClickOn(Icon(folder.Key()).X, Icon(folder.Key()).Y);
        Frames(3);
        ClickOn(Icon(folder.Key()).X, Icon(folder.Key()).Y);
        Frames(3);
        w.Open(Convs.Alerts);
        Say(XivChatType.Party, "Juno Farrow", "pull in five");
        Say(XivChatType.FreeCompany, "Sela Marsh", "hi all");
        ImGui.GetIO().AddMousePosEvent(700, 40);
        Frames(3);
        Shot("9c-folder-closed");
        Ok("folders: another click closes it", folder.Folded && Order().Contains("-" + Convs.Party), Order());
        Ok("folders: with what is unread in it", plugin.Unseen(Convs.Party) + plugin.Unseen(Convs.Company) == 2);
        Drag(Icon(Convs.Near), Icon(folder.Key()), "9d-folder-into");
        Ok("folders: a closed one takes a tab too", folder.Tabs.Contains(Convs.Near) && folder.Tabs.Count == 3, Order());
        Drag(Icon(Convs.Alerts), Icon(folder.Key()) - new Vector2(0, 30));
        Ok("folders: dragging past it doesn't put it in", folder.Tabs.Count == 3 && !folder.Tabs.Contains(Convs.Alerts), Order());
        ClickOn(Icon(folder.Key()).X, Icon(folder.Key()).Y);
        Frames(4);
        Ok("folders: and opens again", !folder.Folded, Order());
        Drag(Icon(Convs.Party), new Vector2(700, 60));
        Ok(
            "folders: popping a tab out keeps it in its folder",
            c.Popouts.Contains(Convs.Party) && folder.Tabs.Contains(Convs.Party) && folder.Tabs.Count == 3,
            Order()
        );
        w.TogglePop(Convs.Party);
        Frames(4);
        Ok("folders: and it comes back there", Order().Contains("." + Convs.Party), Order());
        var bottom = Icon(folder.Tabs[^1]) + new Vector2(0, 20);
        Drag(Icon(folder.Tabs[0]), bottom);
        Ok("folders: dragged out below it", folder.Tabs.Count == 2, Order());
        w.Open(folder.Key());
        plugin.Config.Folders.Clear();
        plugin.Save();
        Ok("folders: gone while it was open", w.View == Convs.Home, w.View);
        c.TabOrder.Clear();
        w.Open(Convs.Home);
        plugin.Store.Clear();

        TestTellFolder();
        c.TellWindow = true;
        c.TellTabs = TabStyle.Side;
        string[] names = ["Juno Farrow", "Sela Marsh", "Hale Winter", "Miri Ashdown", "Corin Bly", "Hazel Frost"];
        foreach (var n in names)
            Say(XivChatType.TellIncoming, n, "hello from " + n.Split(' ')[0]);
        Frames(4);
        string Of(int i) => Convs.Tell(names[i], plugin.HomeWorld);
        var dock = c.Docks.Find(d => d.Tells)!;
        var pop = "Murmur###MurmurPop" + dock.Id;
        ImGui.SetWindowPos(pop, new Vector2(470, 120));
        ImGui.SetWindowSize(pop, new Vector2(400, 320));
        w.NewFolder("Friends", Of(1));
        TabFolders.Put(c.Folders, c.Folders[0], Of(3));
        Frames(5);
        Shot("9e-list-folder");
        var spots = (Dictionary<string, (Vector2 From, Vector2 To)>)typeof(Panels).GetField("spots", Any)!.GetValue(plugin.Panels)!;
        Vector2 Mid(string key) => (spots[key].From + spots[key].To) / 2;
        string List() =>
            string.Join(
                " ",
                TabFolders
                    .Rows(dock.Root.Tabs, c.Folders)
                    .Select(r =>
                        r.IsHead
                            ? "["
                            : (
                                r.Folder is null ? ""
                                : r.Hidden ? "-"
                                : "."
                            ) + Names.Of(r.Conv).Split(' ')[0]
                    )
            );
        folder = c.Folders[0];
        Ok("folders: in the list too", List() == "Juno [ .Sela .Miri Hale Corin Hazel", List());
        Drag(Mid(Of(4)), Mid(Of(3)) - new Vector2(0, 4));
        Ok("folders: a tell dragged between two", List() == "Juno [ .Sela .Corin .Miri Hale Hazel", List());
        ClickOn(Mid(folder.Key()).X, Mid(folder.Key()).Y);
        ImGui.GetIO().AddMousePosEvent(700, 40);
        Frames(4);
        Shot("9f-list-folder-closed");
        Ok("folders: closed in the list", List() == "Juno [ -Sela -Corin -Miri Hale Hazel", List());
        Drag(Mid(Of(5)), Mid(folder.Key()));
        Ok("folders: dropped on the closed one", folder.Tabs.Contains(Of(5)), List());
        ClickOn(Mid(folder.Key()).X, Mid(folder.Key()).Y);
        Frames(4);
        Drag(Mid(Of(1)), Mid(Of(0)) - new Vector2(0, 4));
        Ok("folders: dragged out above", List().StartsWith("Sela Juno ["), List());
        Say(XivChatType.TellIncoming, names[3], "again");
        w.ClosePop(Of(3));
        Frames(3);
        Say(XivChatType.TellIncoming, names[3], "back");
        Frames(4);
        Ok("folders: a closed tell comes back to its folder", List().Contains(".Miri"), List());
        void Options(string entry)
        {
            ClickOn(Mid(folder.Key()).X, Mid(folder.Key()).Y, 1);
            Frames(3);
            var line = LineOf(entry);
            ClickOn(line.X + 6, line.Y + 8);
            Frames(4);
        }

        void Close()
        {
            ImGuiP.ClosePopupToLevel(0, false);
            Frames(3);
        }

        Options("Icon");
        Shot("9g-folder-icons");
        Close();
        Options("Colour");
        Shot("9h-folder-colours");
        var any = LineOf("Pickanycolour");
        ClickOn(any.X - Draw.Px(14), any.Y - Draw.Px(20));
        Frames(3);
        Ok("folders: a colour of its own", folder.Colour != 0 && plugin.Theme.NameSet.Contains(folder.Colour), folder.Colour);
        Close();
        folder.Icon = (int)SettingsWindow.Icons[3];
        w.TogglePop(Of(0));
        TabFolders.Put(c.Folders, folder, Of(0));
        ImGui.GetIO().AddMousePosEvent(700, 40);
        Frames(5);
        Shot("9i-folder-look");
        w.TogglePop(Of(0));
        Frames(4);
        c.TellTabs = TabStyle.Icons;
        folder.Icon = 0;
        folder.Folded = false;
        TabFolders.Put(c.Folders, folder, Of(1));
        c.PeopleLooks[Alts.Key(names[2], plugin.HomeWorld)] = new NameLook { Gradient = true };
        c.PeopleLooks[Alts.Key(names[3], plugin.HomeWorld)] = new NameLook { Gradient = true, Glow = true };
        c.PeopleLooks[Alts.Key(names[4], plugin.HomeWorld)] = new NameLook { Glow = true };
        plugin.Restyle();
        Say(XivChatType.TellIncoming, names[5], "one more");
        ImGui.GetIO().AddMousePosEvent(700, 40);
        Frames(5);
        Shot("9j-icons-folder");
        Ok("folders: with icons, the others can be dragged in", !folder.Tabs.Contains(Of(2)));
        Drag(Mid(Of(2)), Mid(folder.Tabs[0]) + new Vector2(0, 3));
        Ok("folders: and are", folder.Tabs.Contains(Of(2)), List());
        ClickOn(Mid(folder.Key()).X, Mid(folder.Key()).Y);
        ImGui.GetIO().AddMousePosEvent(700, 40);
        Frames(4);
        Shot("9k-icons-folder-closed");
        Ok("folders: closed with icons too", folder.Folded && List().Contains("-Hale"), List());
        c.PeopleLooks.Clear();
        plugin.Restyle();
        var kept = dock.Root.Tabs.Count;
        ClickOn(Mid(folder.Key()).X, Mid(folder.Key()).Y, 1);
        Frames(3);
        var gone = LineOf("Removefolder");
        ClickOn(gone.X + 6, gone.Y + 8);
        Frames(4);
        Ok("folders: removing one keeps its tabs", c.Folders.Count == 0 && dock.Root.Tabs.Count == kept, List());

        c.Folders.Clear();
        c.TabOrder.Clear();
        c.TellTabs = TabStyle.Row;
        c.TellWindow = false;
        c.Popouts.Clear();
        plugin.SyncPopouts();
        plugin.Store.Clear();
        plugin.Store.Closed.Clear();
        plugin.Save();
        ImGui.SetWindowPos(w.WindowName, new Vector2(20, 220));
        ImGui.SetWindowSize(w.WindowName, new Vector2(400, 285));
        Frames(4);
    }

    private void TestTellFolder()
    {
        var (w, c) = (plugin.Window, plugin.Config);
        var middles = (Dictionary<string, float>)typeof(ChatWindow).GetField("middles", Any)!.GetValue(w)!;
        plugin.Store.Clear();
        c.Folders.Clear();
        (c.TellWindow, c.TellFolder) = (false, true);
        plugin.Save();
        w.Open(Convs.Home);
        string[] names = ["Juno Farrow", "Sela Marsh", "Hale Winter"];
        foreach (var n in names)
            Say(XivChatType.TellIncoming, n, "hello from " + n.Split(' ')[0]);
        Say(XivChatType.Say, "Corin Bly", "not a tell");
        Frames(4);
        string Of(int i) => Convs.Tell(names[i], plugin.HomeWorld);
        var key = c.Tells.Key();
        Vector2 Icon(string conv) => new(38, middles.GetValueOrDefault(conv));
        void Press(string conv)
        {
            Frames(2);
            ClickOn(Icon(conv).X, Icon(conv).Y);
            Frames(4);
        }

        string All() => string.Join(" | ", plugin.Store.Get(key).Select(m => m.Text));
        Ok("tell folder: in front of the tells", Enumerable.Range(0, 3).All(i => Icon(key).Y > 0 && Icon(Of(i)).Y > Icon(key).Y));
        w.Input.SetTarget(new Target(Chan.Party));
        Press(key);
        ImGui.GetIO().AddMousePosEvent(700, 40);
        Frames(3);
        Shot("9f-tell-folder");
        Ok("tell folder: writes to the last one", w.Input.Target.Conv == plugin.Store.Tells.First(), w.Input.Target);
        Ok("tell folder: shows all of them", w.View == key && All() == "hello from Juno | hello from Sela | hello from Hale", All());
        Say(XivChatType.TellIncoming, "Miri Ashdown", "me too");
        Frames(4);
        Ok("tell folder: with someone new", All().EndsWith("me too") && c.Tells.Tabs.Count == 4, All());
        Press(key);
        w.Open(Convs.Home);
        Say(XivChatType.TellIncoming, "Miri Ashdown", "hello?");
        Frames(4);
        Shot("9g-tell-folder-closed");
        Ok("tell folder: closed", c.Tells.Folded && Icon(Of(0)).Y == Icon(key).Y);
        w.NewFolder("Friends", Of(1));
        Frames(3);
        Ok(
            "tell folder: one of your own keeps its tells",
            c.Folders is [{ Name: "Friends" }] && !c.Tells.Tabs.Contains(Of(1)) && c.Tells.Tabs.Count == 3
        );
        Ok("tell folder: names aren't written down for it", !Newtonsoft.Json.JsonConvert.SerializeObject(c.Tells).Contains("Juno"));
        w.Open(key);
        c.TellFolder = false;
        plugin.Save();
        Frames(3);
        Ok("tell folder: off", w.View == Convs.Home && Icon(Of(0)).Y != Icon(Of(2)).Y, w.View);
        c.Tells.Folded = false;
        c.Folders.Clear();
        c.TabOrder.Clear();
        plugin.Save();
        plugin.Store.Clear();
        Frames(3);
    }
}
