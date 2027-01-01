using Dalamud.Bindings.ImGui;
using Murmur;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestSettingsSearch()
    {
        var (config, before) = (plugin.Config, H);
        H = 900;
        config.FoldedSettings.Clear();
        plugin.Save();
        var open = Newtonsoft.Json.JsonConvert.SerializeObject(config);
        plugin.Settings.IsOpen = true;
        Frames(4);
        void Find(string s)
        {
            ClickOn(W - 3, 3);
            typeof(SettingsWindow).GetField("find", Any)!.SetValue(plugin.Settings, "");
            Frames(2);
            var box = LineOf("Searchsettings");
            ClickOn(box.X + 10, box.Y + 6);
            foreach (var c in s)
                ImGui.GetIO().AddInputCharacter(c);
            Frames(4);
        }

        Find("flash");
        var text = Paint.Letters();
        Ok(
            "search: finds options on pages you didn't open",
            text.Contains("Flashontell") && text.Contains("Flashtaskbarontell") && text.Contains("Alerts,Flashing"),
            text
        );
        Ok("search: and nothing else", !text.Contains("Bigemoji") && !text.Contains("Theme"));
        Shot("95-search");
        var hit = LineOf("Flashtaskbarontell");
        ClickOn(hit.X + 10, hit.Y + 6);
        Frames(3);
        text = Paint.Letters();
        Ok("search: a click opens its page", text.Contains("Messagepreviews") && text.Contains("Searchsettings"), text);
        var full = LineOf("Fullwindow");
        ClickOn(full.X + 8, full.Y + 6);
        Frames(3);
        Shot("96-search-there");
        Ok("settings: how an open tell flashes", plugin.Config.FlashWindow == TellFlash.Full, plugin.Config.FlashWindow);
        plugin.Config.FlashWindow = TellFlash.Outline;
        Find("spelling");
        Ok("search: each option only once", Paint.Letters().Split("Checkspelling").Length == 2);
        Find("lifestream travel");
        Ok("search: looks in the explanations too", Paint.Letters().Contains("Clickableplaces"), Paint.Letters());
        Find("free company icons");
        Ok("search: options in columns too", Paint.Letters().Contains("FreeCompanyicons"), Paint.Letters());
        Find("saved chat");
        Ok("search: buttons as well", Paint.Letters().Contains("Deletesavedchat"));
        Find("qqq");
        Ok("search: says so when there is nothing", Paint.Letters().Contains("Nothingfound"));
        Find("window");
        Shot("97-search-many");
        plugin.Settings.IsOpen = false;
        Frames(3);
        plugin.Settings.IsOpen = true;
        plugin.Settings.OnOpen();
        Frames(3);
        Ok("search: empty again the next time", Paint.Letters().Contains("Searchsettings"));
        var (was, now) = (
            Newtonsoft.Json.Linq.JObject.Parse(open),
            Newtonsoft.Json.Linq.JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(config))
        );
        var changed = now.Properties()
            .Where(p => p.Name != "Drafts" && !Newtonsoft.Json.Linq.JToken.DeepEquals(p.Value, was[p.Name]))
            .Select(p => p.ToString());
        Ok("search: looking changes no setting", !changed.Any(), string.Join(", ", changed).ReplaceLineEndings(" "));
        plugin.Settings.IsOpen = false;
        H = before;
        Frames(4);
    }
}
