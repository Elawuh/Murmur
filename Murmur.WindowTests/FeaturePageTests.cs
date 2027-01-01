using Dalamud.Bindings.ImGui;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestFeatures()
    {
        var s = plugin.Settings;
        plugin.Run("help");
        Frames(4);
        string Seen() => Paint.Letters().Replace("\n", " ");
        Shot("bar2h-features");
        Ok("features: help opens with them", Seen() is var page && page.Contains("Yourowntabs") && page.Contains("Popoutlayouts"), Seen());

        // What they point to has to be there, also after a setting got another name.
        s.OpenPages();
        Frames(4);
        typeof(SettingsWindow).GetField("find", Any)!.SetValue(s, "a");
        Frames(3);
        s.OpenHelp();
        Frames(3);
        var known = ((System.Collections.IEnumerable)typeof(SettingsWindow).GetField("entries", Any)!.GetValue(s)!)
            .Cast<object>()
            .Select(e =>
                (Page: (string)e.GetType().GetProperty("Page")!.GetValue(e)!, Label: (string)e.GetType().GetProperty("Label")!.GetValue(e)!)
            )
            .ToHashSet();
        var all = HelpPage.Features.SelectMany(g => g.All).ToList();
        var lost = all.Where(f => f.Page.Length > 0 && !known.Contains((f.Page, f.Label))).Select(f => $"{f.Page}/{f.Label}").ToList();
        Ok("features: each one leads to a setting that exists", lost.Count == 0, string.Join(", ", lost));
        Ok("features: each name once", all.DistinctBy(f => f.Name).Count() == all.Count);
        var wide = all.Where(f => Draw.Size(f.Name).X > Draw.Px(152)).Select(f => f.Name).ToList();
        Ok("features: the names fit in front", wide.Count == 0, string.Join(", ", wide));

        Choose("Popoutlayouts");
        Frames(3);
        Shot("bar2i-feature-there");
        Ok(
            "features: a click goes to its setting",
            Seen() is var there && there.Contains("Savecurrentlayout") && !there.Contains("Unansweredtells"),
            Seen()
        );
        plugin.Run("help");
        Frames(4);
        Choose("Notes");
        Ok("features: or opens it", plugin.NoteWindow.IsOpen);
        plugin.NoteWindow.IsOpen = false;
        Frames(3);
    }
}
