using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestTopTabs()
    {
        var (s, c) = (plugin.Settings, plugin.Config);
        Frames(3);
        s.IsOpen = true;
        Frames(4);
        ImGui.SetWindowPos("x###MurmurSettings", new Vector2(60, 60));
        Ok(
            "top tabs: the settings first",
            Paint.Letters().Contains("Searchsettings") && !s.OnActions,
            Paint.Letters().ReplaceLineEndings("~")
        );
        TopTab("Help");
        Ok("top tabs: help", Paint.Letters() is var help && help.Contains("Yourowntabs") && !help.Contains("Searchsettings"));
        TopTab("Settings");
        Ok("top tabs: and back", Paint.Letters() is var back && back.Contains("Searchsettings") && !back.Contains("Yourowntabs"));
        TopTab("Actions");
        Shot("98v-actions");
        Ok("top tabs: actions", s.OnActions && plugin.ActionEditor.IsOpen && Paint.Letters().Contains("Newaction"), Paint.Letters());
        plugin.ActionEditor.New();
        Frames(3);
        Ok("top tabs: a new one", c.Commands.Count(x => x.Name.Length == 0) == 1);
        Shot("98w-new-action");
        TopTab("Settings");
        Ok("top tabs: an empty one isn't kept", !c.Commands.Exists(x => x.Name.Length == 0) && !s.OnActions);
        plugin.Run("actions");
        Frames(4);
        Ok("top tabs: a command goes to the actions", s.OnActions);
        var size = ImGuiP.FindWindowByName("x###MurmurSettings").Size;
        ImGui.SetWindowSize("x###MurmurSettings", new Vector2(Draw.Px(390), Draw.Px(300)));
        Frames(4);
        Shot("98x-actions-small");
        ImGui.SetWindowSize("x###MurmurSettings", size);
        s.IsOpen = false;
        Frames(3);
        s.IsOpen = true;
        Frames(4);
        Ok("top tabs: the settings again the next time", Paint.Letters().Contains("Searchsettings") && !s.OnActions);
        s.IsOpen = false;
        Frames(3);
    }

    private void TestSettingsList()
    {
        var (c, s, before) = (plugin.Config, plugin.Settings, H);
        H = 900;
        c.FoldedSettings.Clear();
        s.IsOpen = true;
        ClickOn(W - 3, 3);
        Frames(4);
        ImGui.SetWindowPos("x###MurmurSettings", new Vector2(60, 60));
        ImGui.SetWindowSize("x###MurmurSettings", new Vector2(Draw.Px(740), Draw.Px(560)));
        Frames(3);
        string Marked() => (string)typeof(SettingsWindow).GetField("part", Any)!.GetValue(s)!;
        // By the left edge, as the sections on the right have the same names.
        Vector2 Row(string name)
        {
            var side = Child("side")!.Value;
            var all = Paint.FindAll(name).Where(p => p.X < side.Pos.X + side.Size.X).ToList();
            return all.Count > 0 ? all[0] : new Vector2(5, 5);
        }
        void Click(string name)
        {
            var at = Row(name);
            ClickOn(at.X + 6, at.Y + 6);
            Frames(5);
        }

        foreach (var chapter in s.Chapters)
        {
            if (Row(chapter.Name) == new Vector2(5, 5))
                Ok("settings list: has " + chapter.Name, false, Paint.Letters());
            else if (Child("page" + chapter.Name, false) is null)
                Click(chapter.Name);
            var page = Child("page" + chapter.Name, false);
            Ok($"settings list: {chapter.Name} opens", page is { } p && p.Scroll.Y == 0, page is { });
            foreach (var topic in chapter.Topics.Where(t => t.There?.Invoke() != false))
            {
                Click(topic.Name.Replace(" ", ""));
                var inside = Child("page" + chapter.Name)!.Value;
                var head = Paint.FindAll(topic.Name.Replace(" ", "")).Where(x => x.X > inside.Pos.X).ToList();
                Ok(
                    $"settings list: {topic.Name} is jumped to",
                    Marked() == topic.Name
                        && head.Exists(x => x.Y < inside.Pos.Y + Draw.Px(30) || inside.Scroll.Y >= inside.ScrollMax.Y - 1),
                    (Marked(), inside.Scroll.Y, inside.ScrollMax.Y, string.Join(" ", head))
                );
            }

            Shot("98s-" + chapter.Name);
        }

        Click("Appearance");
        Click("Colours");
        var right = Child("pageAppearance")!.Value;
        ImGui.GetIO().AddMousePosEvent(right.Pos.X + 200, right.Pos.Y + 200);
        ImGui.GetIO().AddMouseWheelEvent(0, 50);
        Frames(6);
        Ok("settings list: what is marked follows the page", Marked() == "Theme", Marked());

        // Folding.
        var theme = Paint.FindAll("Theme").First(p => p.X > right.Pos.X);
        ClickOn(theme.X + 6, theme.Y + 6);
        Ok(
            "settings list: a section folds",
            c.FoldedSettings.Contains("Theme") && !Paint.Letters().Contains("Sharetheme"),
            Paint.Letters()
        );
        ImGui.GetIO().AddMousePosEvent(right.Pos.X + 200, right.Pos.Y + 400);
        Frames(4);
        Shot("98t-folded");
        s.IsOpen = false;
        Frames(3);
        s.IsOpen = true;
        Frames(4);
        Ok("settings list: and stays so", !Paint.Letters().Contains("Sharetheme"));
        Click("Theme");
        Ok("settings list: jumping to it opens it", Paint.Letters().Contains("Sharetheme") && c.FoldedSettings.Count == 0);
        Click("Appearance");
        Ok(
            "settings list: a click folds the names away",
            Row("Hidingandduties") == new Vector2(5, 5) && Paint.Letters().Contains("Sharetheme")
        );
        Click("Appearance");
        Ok("settings list: and another brings them back", Row("Hidingandduties") != new Vector2(5, 5));

        ImGui.SetWindowSize("x###MurmurSettings", new Vector2(Draw.Px(400), Draw.Px(420)));
        Frames(5);
        Shot("98u-narrow");
        Ok("settings list: only icons in a small window", Child("side")!.Value.Size.X < Draw.Px(40));
        var icons = Child("side")!.Value;
        ClickOn(icons.Pos.X + (icons.Size.X / 2), icons.Pos.Y + (ImGui.GetFrameHeight() * 1.5f) + Draw.Px(2));
        Frames(4);
        Ok("settings list: which work as well", Child("pageChat", false) is not null);

        // Pointing at them opens the list over the page.
        var still = Child("pageChat")!.Value.Pos;
        Frames(30);
        Shot("98u-narrow-open");
        Ok("settings list: opens under the mouse", Child("side")!.Value.Size.X > Draw.Px(120) && Paint.Letters().Contains("Popouts"));
        Ok("settings list: and the page stays where it is", Child("pageChat")!.Value.Pos == still);
        var tells = Paint.FindAll("Tells").OrderBy(p => p.X).FirstOrDefault();
        ClickOn(tells.X + 6, tells.Y + 8);
        Frames(6);
        Ok("settings list: a section can be picked there", plugin.Settings.GetType().GetField("part", Any)!.GetValue(s) is "Tells");
        var checks = plugin.Config.KeepPopped;
        ImGui.GetIO().AddMousePosEvent(still.X + Draw.Px(250), still.Y + Draw.Px(120));
        Frames(30);
        Ok("settings list: and closes again", Child("side")!.Value.Size.X < Draw.Px(40) && plugin.Config.KeepPopped == checks);
        Shot("98u-narrow-closed");
        ImGui.SetWindowSize("x###MurmurSettings", new Vector2(Draw.Px(740), Draw.Px(560)));
        s.IsOpen = false;
        H = before;
        Frames(4);

        ImGuiWindowPtr? Child(string name, bool must = true)
        {
            var windows = ImGui.GetCurrentContext().Windows;
            for (var i = 0; i < windows.Size; i++)
                if (
                    windows[i].WasActive
                    && System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)windows[i].Name) is { } n
                    && n.Contains("MurmurSettings/" + name)
                )
                    return windows[i];
            return must ? throw new InvalidOperationException("no " + name) : null;
        }
    }
}
