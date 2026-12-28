using System.Collections;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Text;
using Murmur;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    // The same picture twice: drawn from scratch, and from what was kept.
    private void TestKeptDrawing()
    {
        const string Main = "Murmur###MurmurMain";
        var (w, config, here, io) = (plugin.Window, plugin.Config, plugin.HomeWorld, ImGui.GetIO());
        var stream = typeof(ChatWindow).GetField("stream", Any)!.GetValue(w)!;

        int Kept() =>
            ((IEnumerable)typeof(StreamView).GetField("blocks", Any)!.GetValue(stream)!)
                .Cast<object>()
                .Sum(b =>
                    ((IEnumerable)b.GetType().GetField("Lines")!.GetValue(b)!)
                        .Cast<object>()
                        .Count(l => l.GetType().GetField("Kept")!.GetValue(l) is not null)
                );

        byte[] Picture(bool off)
        {
            Drawn.Off = off;
            Frames(off ? 3 : 16);
            var file = Path.Combine(outDir, "kept.tmp");
            Paint.Save(file, W, H, (_, _) => new Vector3(0.2f, 0.25f, 0.3f));
            var all = File.ReadAllBytes(file);
            File.Delete(file);
            return all;
        }

        void Same(string what)
        {
            var (anew, kept) = (Picture(true), Picture(false));
            // The clock may have moved on in between.
            if (!anew.AsSpan().SequenceEqual(kept))
                anew = Picture(true);
            Drawn.Off = false;
            Frames(16);
            var differ = anew.Length == kept.Length ? anew.Zip(kept).Count(p => p.First != p.Second) : -1;
            Ok($"kept: {what} looks the same", differ == 0 && Kept() > 3, $"{differ} bytes differ, {Kept()} kept");
        }

        ClickOn(W - 3, 3);
        io.AddMousePosEvent(620, 100);
        config.PeopleLooks[$"Juno Farrow@{here}"] = new NameLook { Gradient = true, To = 0xffa25fff };
        config.PeopleLooks[$"Miri Ashdown@{here}"] = new NameLook { Glow = true };
        config.JobIcons = config.WorldIcon = true;
        // Those pulse, so no two pictures of them are the same.
        config.FlashTells = false;
        Say(XivChatType.Say, "Nell Ashby", "from far away :heart:", 56);
        plugin.Restyle();
        Same("blocks");
        config.Layout = Murmur.Layout.Rows;
        plugin.Restyle();
        Same("rows");
        config.Layout = Murmur.Layout.Blocks;
        config.Theme = "Paper";
        plugin.Restyle();
        Same("a light theme");
        config.Theme = "Plum";
        plugin.Restyle();
        Frames(20);
        ImGui.SetWindowPos(Main, w.At + new Vector2(13, -7));
        Same("a moved window");
        ImGui.SetWindowPos(Main, w.At + new Vector2(0.5f, 0.5f));
        Same("a window between pixels");
        ImGui.SetWindowSize(Main, new Vector2(w.Width - 45, w.Height));
        Same("a narrower window");
        io.AddMousePosEvent(w.At.X + 200, w.At.Y + 200);
        Frames(2);
        io.AddMouseWheelEvent(0, 2);
        Frames(4);
        io.AddMousePosEvent(620, 100);
        Same("scrolled up");
        ((StreamView)stream).ScrollToEnd();
        Frames(20);
        var before = Kept();
        plugin.HideNames(true);
        Frames(16);
        Ok("kept: nothing is kept while names are hidden", before > 3 && Kept() == 0, (before, Kept()));
        plugin.HideNames(false);
        Same("names back again");

        // The mouse needs the real thing.
        var name = LineOf("NellAshby");
        ClickOn(name.X + 10, name.Y + 8);
        Frames(4);
        Ok("kept: a click on a name still opens its menu", Paint.Letters().Contains("Sendatell"));
        ClickOn(W - 3, 3);
        io.AddMousePosEvent(620, 100);
        Frames(16);
        ClickOn(name.X + 10, name.Y + 8, 1);
        Ok("kept: and it is kept again after that", Kept() > 3, Kept());
        ClickOn(W - 3, 3);
        io.AddMousePosEvent(620, 100);
        Frames(4);

        // The game may unload its icons at any time. Then a kept message must not use them again.
        Drawn? Far() =>
            ((IEnumerable)typeof(StreamView).GetField("blocks", Any)!.GetValue(stream)!)
                .Cast<object>()
                .SelectMany(b => ((IEnumerable)b.GetType().GetField("Lines")!.GetValue(b)!).Cast<object>())
                .Select(l =>
                    (
                        Kept: (Drawn?)l.GetType().GetField("Kept")!.GetValue(l),
                        Message: (Murmur.Store.ChatMessage)l.GetType().GetField("Message")!.GetValue(l)!
                    )
                )
                .Last(l => l.Message.Name == "Nell Ashby")
                .Kept;
        var sheet = plugin.EmojiArt.Sheet;
        var icons = sheet()!.Handle;
        Frames(16);
        Ok("kept: an icon of the game can be kept", Far()?.Uses(icons) == true);
        plugin.EmojiArt.Sheet = () => null;
        Frames(1);
        var used = false;
        for (var i = 0; i < ImGui.GetDrawData().CmdListsCount; i++)
        for (var c = 0; c < ImGui.GetDrawData().Handle->CmdLists[i]->CmdBuffer.Size; c++)
            used |= ImGui.GetDrawData().Handle->CmdLists[i]->CmdBuffer.Data[c].TextureId == icons;
        Ok("kept: not used once it is unloaded", !used);
        plugin.EmojiArt.Sheet = sheet;
        Frames(16);
        Ok("kept: it is back once it is loaded again", Far()?.Uses(icons) == true);

        plugin.Config.PeopleLooks.Clear();
        plugin.Restyle();
        Drawn.Off = false;
        Frames(3);
    }
}
