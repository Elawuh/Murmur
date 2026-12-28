using Dalamud.Game.Text;
using Murmur.Core;

public sealed unsafe partial class WindowTests
{
    private void TestEmoteNames()
    {
        const string Hale = "Hale Winter",
            Juno = "Juno Farrow",
            Miri = "Miri Ashdown";
        var (w, config) = (plugin.Window, plugin.Config);
        plugin.Store.Clear();
        w.Open(Convs.Near);
        Say(XivChatType.Say, Juno, "hello");
        Say(XivChatType.Say, Miri, "hi");
        Say(XivChatType.CustomEmote, Hale, "gives ear wiggles to Juno Farrow.");
        Frames(4);
        var paint = plugin.Theme;
        Ok(
            "emotes: whoever it's aimed at has their colour",
            Paint.InkOf("JunoFarrow.") == paint.NameColour(Juno),
            $"{Paint.InkOf("JunoFarrow."):x8}"
        );
        Ok("emotes: the rest keeps the emote colour", Paint.InkOf("givesearwiggles") == paint.Colour(Convs.Near, XivChatType.CustomEmote));
        Say(XivChatType.CustomEmote, Hale, "walks to Old Gridania with Miri Ashdown's hat.");
        Say(XivChatType.StandardEmote, Hale, "Hale Winter beckons to Nell Ashby.");
        Say(
            XivChatType.CustomEmote,
            Hale,
            new Dalamud.Game.Text.SeStringHandling.SeString()
                .Append("pokes Tam Reed")
                .Append(
                    new Dalamud.Game.Text.SeStringHandling.Payloads.IconPayload(
                        Dalamud.Game.Text.SeStringHandling.BitmapFontIcon.CrossWorld
                    )
                )
                .Append("Sophia.")
        );
        Frames(4);
        var plain = paint.Colour(Convs.Near, XivChatType.CustomEmote);
        Ok("emotes: a place isn't a person", Paint.InkOf("OldGridania") == plain, $"{Paint.InkOf("OldGridania"):x8}");
        Ok(
            "emotes: someone's hat still names them",
            Paint.InkOf("MiriAshdown'shat") == paint.NameColour(Miri) && Paint.InkOf("'shat") == plain
        );
        Ok(
            "emotes: both names in the game's own ones",
            Paint.InkOf("HaleWinterbeckons") == paint.NameColour(Hale) && Paint.InkOf("NellAshby") == paint.NameColour("Nell Ashby")
        );
        Ok("emotes: someone from another world", Paint.InkOf("TamReed") == paint.NameColour("Tam Reed"), $"{Paint.InkOf("TamReed"):x8}");
        Shot("37b-emote-names");
        config.NameColours = false;
        plugin.Save();
        Frames(4);
        Ok("emotes: no colours when they're switched off", Paint.InkOf("NellAshby") == plain, $"{Paint.InkOf("NellAshby"):x8}");
        config.NameColours = true;
        plugin.Save();
        Frames(4);
        w.Open(Convs.Home);
        Frames(2);
    }
}
