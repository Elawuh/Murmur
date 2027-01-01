using Dalamud.Bindings.ImGui;

public sealed unsafe partial class WindowTests
{
    private void TestLongLists()
    {
        var config = plugin.Config;
        var words = config.HighlightWords.ToList();
        var before = H;
        H = 1240;
        plugin.Settings.IsOpen = true;
        Frames(4);
        var size = ImGuiP.FindWindowByName("x###MurmurSettings").Size;
        ImGui.SetWindowSize("x###MurmurSettings", size with { Y = 1090 });
        config.HighlightWords.Clear();
        config.HighlightWords.AddRange(["one", "two"]);
        SettingsPage("Highlighted words");
        var shortest = Paint.Letters();
        Ok("settings: a short list is shown whole", shortest.Contains("Removeone") && shortest.Contains("Removetwo"), shortest);
        config.HighlightWords.Clear();
        config.HighlightWords.AddRange(Enumerable.Range(1, 40).Select(i => $"word{i:00}"));
        Frames(5);
        Shot("82-long-list");
        var letters = Paint.Letters();
        Ok("settings: a long one doesn't stretch the window", letters.Contains("word01") && !letters.Contains("word40"), letters);
        Ok("settings: what's below it stays in reach", Paint.Find("Addaword") is { Y: < 1200 }, Paint.Find("Addaword"));
        var at = LineOf("Removeword03");
        ImGui.GetIO().AddMousePosEvent(at.X + 90, at.Y + 6);
        Frames(2);
        for (var i = 0; i < 20; i++)
        {
            ImGui.GetIO().AddMouseWheelEvent(0, -5);
            Frames(1);
        }
        Frames(3);
        letters = Paint.Letters();
        Ok("settings: and it scrolls to the end", letters.Contains("word40") && !letters.Contains("word01"), letters);
        at = LineOf("Removeword40");
        ClickOn(at.X + 6, at.Y + 6);
        Ok("settings: the last one can be removed", config.HighlightWords.Count == 39 && !config.HighlightWords.Contains("word40"));
        config.HighlightWords.Clear();
        config.HighlightWords.AddRange(words);
        ImGui.SetWindowSize("x###MurmurSettings", size);
        Frames(4);
        plugin.Settings.IsOpen = false;
        H = before;
        Frames(4);
    }
}
