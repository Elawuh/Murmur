using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Murmur;
using Murmur.Core;
using Murmur.Text;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestPluginTags()
    {
        var (config, w) = (plugin.Config, plugin.Window);
        var on = ((Fake)(object)Svc.Interface).On;
        var before = on["get_InstalledPlugins"];
        var all = new[] { Installed("Quillwork", "Quillwork", "1.0.0.0"), Installed("OhTeacup", "Oh Teacup!", "1.0.0.0") };
        on["get_InstalledPlugins"] = _ => all;
        plugin.PluginTags.GetType().GetField("read", Any)!.SetValue(plugin.PluginTags, default(DateTime));

        w.Open(Convs.Alerts);
        Say(XivChatType.Debug, "", "[Quillwork] Your page is ready");
        Say(XivChatType.Debug, "", new SeStringBuilder().AddUiForeground("[Oh Teacup!] ", 25).AddText("The kettle is on").Build());
        Say(XivChatType.Debug, "", "[Somebody Else] stays as it is");
        Frames(6);
        Shot("m0-plugin-tags");
        var text = Paint.Letters();
        Ok(
            "plugin tags: the name without its brackets",
            text.Contains("QuillworkYourpageisready") && !text.Contains("[Quillwork]") && text.Contains("OhTeacup!Thekettleison"),
            text
        );
        Ok("plugin tags: one that isn't a plugin stays", text.Contains("[SomebodyElse]staysasitis"));
        var said = plugin.Store.Get(Convs.Alerts)[^3];
        Ok("plugin tags: copying it gives what was said", said.Text == "[Quillwork] Your page is ready", said.Text);
        config.PluginTags = false;
        plugin.Save();
        Frames(4);
        Ok("plugin tags: can be turned off", Paint.Letters().Contains("[Quillwork]Yourpageisready"));
        config.PluginTags = true;
        plugin.Save();
        Frames(4);

        var line = LineOf("Quillwork");
        ClickOn(line.X + 120, line.Y + 6, 1);
        Frames(4);
        Shot("m1-plugin-menu");
        Inside("Quillwork");
        var mute = LineOf("Mute");
        ClickOn(mute.X + 8, mute.Y + 5);
        Frames(6);
        Ok("plugin tags: muted from the menu", config.MutedPlugins is ["Quillwork"] && !Paint.Letters().Contains("Yourpageisready"));
        Say(XivChatType.Debug, "", "[Quillwork] Another page");
        Frames(4);
        Ok("plugin tags: a muted one stays quiet", !Paint.Letters().Contains("Anotherpage") && Paint.Letters().Contains("Thekettleison"));
        w.AskWho(w.Search);
        Frames(4);
        Shot("m2-muted-list");
        var undo = LineOf("Quillwork");
        ClickOn(undo.X + 8, undo.Y + 5);
        Frames(6);
        Ok("plugin tags: and comes back", config.MutedPlugins.Count == 0 && Paint.Letters().Contains("Anotherpage"), Paint.Letters());

        Press(ImGuiKey.Escape, 2);
        w.Open(Convs.Home);
        on["get_InstalledPlugins"] = before;
        plugin.PluginTags.GetType().GetField("read", Any)!.SetValue(plugin.PluginTags, default(DateTime));
        Frames(3);
    }
}
