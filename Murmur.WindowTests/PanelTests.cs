using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestPanels()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow";
        var (w, config, here) = (plugin.Window, plugin.Config, plugin.HomeWorld);
        var tell = Convs.Tell(Hale, here);
        Panel Panel(string id) => plugin.Panels.All[id];
        void Put(string id, float x, float y, float wide, float high)
        {
            ImGui.SetWindowPos($"Murmur###MurmurPop{id}", new Vector2(x, y));
            ImGui.SetWindowSize($"Murmur###MurmurPop{id}", new Vector2(wide, high));
            Frames(3);
        }
        void Wait()
        {
            for (var until = DateTime.Now.AddSeconds(0.7); DateTime.Now < until; )
                Frames(1);
        }
        void Drafts() => plugin.GetType().GetMethod("SaveDrafts", Any)!.Invoke(plugin, [true]);

        plugin.Previews.Drop(_ => true);
        plugin.Store.Clear();
        config.Popouts.Clear();
        plugin.SyncPopouts();
        plugin.Settings.IsOpen = false;
        config.HideTells = false;
        config.AskFirst = true;
        config.KeepFocus = true;
        config.SaveHistory = true;
        Say(XivChatType.TellIncoming, Hale, "are you coming tonight?");
        Say(XivChatType.FreeCompany, Juno, "maps at nine");
        Say(XivChatType.Say, Juno, "evening all");
        w.Open(Convs.Company);
        w.Focus(null, "");
        Frames(3);
        Clear();
        Type("begun in the main box");
        w.TogglePop(Convs.Company);
        Frames(6);
        Put(Convs.Company, 560, 20, 280, 200);
        var fc = Panel(Convs.Company).Input;
        Ok("panels: what you had begun moves along", fc.Text == "begun in the main box" && w.Input.Text == "", $"{fc.Text}|{w.Input.Text}");
        w.TogglePop(tell);
        w.TogglePop(Convs.Near);
        Frames(6);
        Put(tell, 560, 230, 280, 180);
        Put(Convs.Near, 560, 420, 280, 180);
        Say(XivChatType.Say, Juno, "x");
        Panel(Convs.Near).Input.SetText("teh edge", 8);
        Frames(4);
        Panel(Convs.Near).Input.SetText("", 0);
        w.Input.SetText("teh edge", 8);
        var was = w.At;
        ImGui.SetWindowPos("Murmur###MurmurMain", new Vector2(20, 540));
        Frames(4);
        ImGui.SetWindowPos("Murmur###MurmurMain", was);
        w.Input.SetText("", 0);
        Frames(3);
        Ok("panels: a box off the screen does no harm", true);
        Put(Convs.Near, 560, 420, 280, 135);
        Shot("90-panels");
        var (hale, near) = (Panel(tell).Input, Panel(Convs.Near).Input);
        void Leave()
        {
            ClickOn(W - 3, 3);
            Frames(4);
        }
        near.Focus();
        Frames(4);
        Leave();
        Ok("enter: opens the main window", !near.Active && !w.EnterTo(""));
        config.EnterOpens[""] = Murmur.Configuration.LastWindow;
        Ok("enter: or the popout you typed in last", w.EnterTo(""));
        Frames(4);
        Ok("enter: which is ready to type in", near.Active && !w.Input.Active);
        Leave();
        w.Focus(null, "");
        Frames(4);
        Leave();
        Ok("enter: not after typing in the main window", !plugin.Panels.TypeAgain());
        near.Focus();
        Frames(4);
        Leave();
        config.NoTextBox.Add(Convs.Near);
        Ok("enter: nor when it has no text box any more", !plugin.Panels.TypeAgain());
        Ok("enter: the main window instead", w.EnterTo(""));
        Frames(4);
        Ok("enter: ready to type in as well", w.Input.Active && !near.Active, w.View);
        Leave();
        config.NoTextBox.Remove(Convs.Near);
        config.EnterOpens.Clear();
        Ok(
            "panels: each has its own channel",
            fc.Target.Chan == Chan.FreeCompany && hale.Target is { Chan: Chan.Tell, Name: Hale } && near.Target == Target.Say,
            $"{fc.Target}{hale.Target}{near.Target}"
        );

        ClickOn(660, 390);
        Type("on my way");
        Frames(2);
        Shot("91-typing");
        Ok(
            "panels: typing goes in the one you clicked",
            hale.Active && hale.Text == "on my way" && !w.Input.Active && w.Input.Text == "" && fc.Text == "begun in the main box",
            $"{hale.Text}|{w.Input.Text}|{fc.Text}"
        );
        Wait();
        var count = sent.Count;
        Press(ImGuiKey.Enter);
        Ok(
            "panels: Enter sends it there",
            sent.Count == count + 1 && sent[^1] == $"/tell {Hale}@{here} on my way" && hale.Text == "",
            sent.LastOrDefault()
        );
        Ok("panels: and you stay in it", hale.Active);
        Type("x");
        Ok("panels: ready for more", hale.Text == "x", hale.Text);
        Press(ImGuiKey.Backspace);
        Press(ImGuiKey.UpArrow);
        Ok("panels: Up brings back what you sent", hale.Text == "on my way", hale.Text);
        hale.SetText("", 0);
        Frames(3);

        ClickOn(660, 200);
        Frames(2);
        fc.SetText("maps are on", 11);
        Frames(2);
        Wait();
        count = sent.Count;
        Press(ImGuiKey.Enter);
        Ok(
            "panels: no asking, the panel is the answer",
            sent.Count == count + 1 && sent[^1] == "/freecompany maps are on",
            sent.LastOrDefault()
        );
        Type("/p hello");
        Ok("panels: a command stays a command", fc.Target.Chan == Chan.FreeCompany && fc.Text == "/p hello", $"{fc.Target}|{fc.Text}");
        Frames(2);
        Shot("92-command");
        Wait();
        Press(ImGuiKey.Enter);
        Ok(
            "panels: and goes where it says",
            sent[^1].StartsWith("/p") && sent[^1].EndsWith(" hello") && fc.Target.Chan == Chan.FreeCompany,
            sent[^1]
        );
        ClickOn(700, 535);
        Type("/y hey");
        Ok("panels: Nearby can yell", near.Target.Chan == Chan.Yell && near.Text == "hey", $"{near.Target}|{near.Text}");
        ClickOn(575, 535);
        Frames(4);
        Shot("93-channels");
        var menu = Paint.Letters().Split('\n').Last(s => s.Contains("/sh"));
        Ok("panels: only its own channels to pick from", menu.Contains("/y") && !menu.Contains("/fc"), menu);
        Press(ImGuiKey.Escape);
        near.SetTarget(Target.Say);
        near.SetText("", 0);
        Frames(3);

        w.Open(Convs.Home);
        w.Focus(new Target(Chan.Tell, 0, Hale, here), "");
        Frames(4);
        Ok("panels: replying to someone with a panel goes there", hale.Active && !w.Input.Active);
        Ok("panels: links go to the last box used", plugin.Box == hale);
        w.Focus(null, "");
        Frames(4);
        Ok("panels: or the main one", w.Input.Active && plugin.Box == w.Input && !hale.Active);

        ClickOn(660, 390);
        Type(":smi");
        Frames(3);
        Shot("94-suggest");
        Press(ImGuiKey.Tab);
        Frames(2);
        Ok("panels: Tab fills in here too", hale.Text.StartsWith(":smi") && hale.Text.Length > 5, hale.Text);
        hale.SetText("", 0);
        Frames(3);
        Type("a rather long reply that will not fit on one line of such a small panel at all");
        Put(tell, 560, 230, 170, 120);
        Frames(4);
        Shot("95-tiny");
        Ok(
            "panels: a long reply stays whole",
            hale.Text == "a rather long reply that will not fit on one line of such a small panel at all",
            hale.Text
        );
        Put(tell, 560, 230, 280, 180);

        Drafts();
        var me = config.Drafts.Values.FirstOrDefault(d => d.Keys.Any(k => k.StartsWith("panel:")));
        Ok(
            "panels: unsent text is saved",
            me?.GetValueOrDefault($"panel:{tell}/tell {Hale}@{here} ")?.StartsWith("a rather") == true,
            string.Join(",", config.Drafts.Values.SelectMany(d => d.Keys))
        );
        var saved = config.Drafts.ToDictionary(d => d.Key, d => d.Value.ToDictionary());
        plugin.GetType().GetField("character", Any | System.Reflection.BindingFlags.IgnoreCase)?.SetValue(plugin, "");
        w.Input.Import(saved.Values.First(d => d.Count > 0));
        Ok(
            "panels: the main box leaves it alone",
            w.Input.Export().Keys.All(k => k.StartsWith('/')),
            string.Join(",", w.Input.Export().Keys)
        );
        w.TogglePop(tell);
        Frames(6);
        w.Open(tell);
        Frames(4);
        Ok("panels: closing one gives it back", w.Input.Text.StartsWith("a rather long") && !plugin.IsPopped(tell), w.Input.Text);
        w.Input.SetText("", 0);
        Frames(2);

        var tab = new CustomTab
        {
            Id = "tab:9",
            Name = "Friends",
            From = [Convs.Party, Convs.Company, Sources.Tells],
        };
        config.Tabs.Add(tab);
        plugin.TabsChanged();
        w.TogglePop(tab.Id);
        w.TogglePop(Convs.Alerts);
        Frames(6);
        Put(tab.Id, 560, 230, 280, 180);
        Put(Convs.Alerts, 860, 20, 280, 180);
        Shot("96-tab");
        var mix = Panel(tab.Id);
        Ok("panels: your own tab types in its channel", mix.Typing && mix.Input.Target.Chan == Chan.Party, mix.Input.Target);
        Ok("panels: alerts have no box", !Panel(Convs.Alerts).Typing);
        tab.From = [Sources.Tells];
        config.Tabs.Clear();
        config.Tabs.Add(tab);
        config.Popouts.Remove(tab.Id);
        plugin.SyncPopouts();
        config.Popouts.Add(tab.Id);
        plugin.TabsChanged();
        plugin.SyncPopouts();
        Frames(4);
        mix = Panel(tab.Id);
        var to = mix.Input.Target;
        Say(XivChatType.TellIncoming, Juno, "hi!");
        Frames(4);
        Ok(
            "panels: another tell never changes who you're writing to",
            to is { Chan: Chan.Tell, Name: Hale } && mix.Input.Target == to,
            $"{to} {mix.Input.Target}"
        );
        config.PanelInput = false;
        Frames(4);
        Shot("97-off");
        Ok("panels: can be turned off", !mix.Typing && plugin.Box == w.Input && plugin.PanelFor(new Target(Chan.FreeCompany)) is null);
        ClickOn(590, 34);
        Frames(3);
        Ok("panels: then the name types in the main box", w.Input.Active && w.Input.Target.Chan == Chan.FreeCompany, w.Input.Target);
        config.PanelInput = true;
        config.Tabs.Clear();
        config.Popouts.Clear();
        plugin.TabsChanged();
        plugin.SyncPopouts();
        w.Open(Convs.Home);
        Frames(3);
        plugin.Settings.IsOpen = true;
        Frames(4);
        SettingsPage("Popouts");
        Shot("98-settings");
        Ok("panels: the setting is there", Paint.Letters().Contains("Textboxinpopouts"));
        plugin.Settings.IsOpen = false;
        Frames(2);
    }
}
