using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.UI;

public sealed unsafe partial class WindowTests
{
    private void TestModdedEmotes(Picker picker)
    {
        string See()
        {
            Frames(3);
            return Paint.Letters().Replace("\n", " ");
        }

        var emotes = plugin.Actions.Emotes();
        uint Id(string command) => emotes.First(e => e.Command == command).Id;
        var asked = 0;
        var (lantern, chair) = (new ModdedEmotes.Mod("Lantern Dance", "Lantern Dance folder"), new ModdedEmotes.Mod("Cosy Chair", "Cosy"));
        static ModdedEmotes.Emote All(params ModdedEmotes.Change[] changes) =>
            new(changes, changes.Select(c => c.Way).Append("default chair pose").Append("default ground pose").ToHashSet());
        Dictionary<uint, ModdedEmotes.Emote>? now = new()
        {
            [Id("/dance")] = All(new(lantern, EmotePart.Animation, "standing"), new(lantern, EmotePart.Sound, "standing")),
            [Id("/lounge")] = All(
                new(lantern, EmotePart.Animation, "chair pose 2"),
                new(lantern, EmotePart.Animation, "chair pose 1"),
                new(chair, EmotePart.Animation, "ground pose 1")
            ),
            [Id("/changepose")] = All(
                new(lantern, EmotePart.Animation, "default pose"),
                new(lantern, EmotePart.Animation, "pose 1"),
                new(lantern, EmotePart.Animation, "pose 2"),
                new(chair, EmotePart.Animation, "pose 4"),
                new(chair, EmotePart.Animation, "chair pose 1")
            ),
            [Id("/wave")] = All(new ModdedEmotes.Change(new("", ""), EmotePart.Animation, "standing")),
        };
        var (read, time) = (Murmur.Plugin.ReadMods, DateTime.UtcNow);
        Murmur.Plugin.ReadMods = () =>
        {
            asked++;
            return now is { } all ? () => all : null;
        };
        plugin.ModdedEmotes.Now = () => time;
        var (postures, poses) = (Murmur.Game.Postures.Now, new Poses("standing", 2, 1, 0, "pose 2"));
        Murmur.Game.Postures.Now = () => poses;
        void Open(string find = "")
        {
            Press(ImGuiKey.Escape);
            Frames(3);
            picker.Open();
            Frames(6);
            var at = LineOf("Emotes");
            ClickOn(at.X + 6, at.Y + 9);
            Frames(3);
            // It is read beside the game.
            Thread.Sleep(30);
            foreach (var ch in find)
                ImGui.GetIO().AddInputCharacter(ch);
            Frames(5);
        }

        string Tip(string command)
        {
            var at = LineOf(command);
            ImGui.GetIO().AddMousePosEvent(at.X, at.Y + 6);
            return See();
        }

        time += TimeSpan.FromMinutes(1);
        Open("dance");
        var tip = Tip("/dance");
        Shot("62f-modded-emote");
        Ok(
            "modded emotes: says which mod, and what of it",
            tip.Contains("LanternDance:animation,sound") && tip.Contains("Right-clickforoptions"),
            tip
        );
        Ok("modded emotes: asked once, however much is typed", asked == 1, asked);
        var row = LineOf("/dance");
        void Menu(string pick)
        {
            ClickOn(row.X, row.Y + 6, 1);
            Frames(4);
            if (pick != "Favourite")
                Shot("62h-modded-menu" + pick);
            var at = LineOf(pick);
            ClickOn(at.X + 6, at.Y + 6);
            Frames(4);
        }
        var shown = new List<string>();
        var works = false;
        var show = Murmur.Game.Penumbra.Show;
        Murmur.Game.Penumbra.Show = m =>
        {
            shown.Add(m.Folder);
            return works;
        };
        plugin.Config.EmoteKept.Clear();
        var before = sent.Count;
        Menu("Favourite");
        Ok("modded emotes: still a favourite from the menu", plugin.Config.EmoteKept is ["/dance"] && shown.Count == 0);
        Menu("OpeninPenumbra");
        Ok("modded emotes: says when Penumbra can't open it", shown.Count == 1 && See().Contains("Penumbracouldn'topenthatmod"), See());
        works = true;
        Open("dance");
        Menu("OpeninPenumbra");
        Ok(
            "modded emotes: opens the mod that wins, and sends nothing",
            shown is [_, "Lantern Dance folder"] && sent.Count == before && !See().Contains("Showinchat"),
            string.Join(",", shown)
        );
        plugin.Config.EmoteKept.Clear();
        Open("/lounge");
        tip = Tip("/lounge");
        Shot("62i-modded-sit");
        Ok(
            "modded emotes: a line for each mod",
            tip.Contains("LanternDance:animation(chairpose2,1)") && tip.Contains("CosyChair:animation(groundpose1)"),
            tip
        );
        row = LineOf("/lounge");
        Menu("CosyChair");
        Ok("modded emotes: and a jump for each", shown is [_, _, "Cosy"], string.Join(",", shown));
        Murmur.Game.Penumbra.Show = show;
        Open("/lounge");
        poses = poses with { Chair = 0, Ground = 0 };
        tip = Tip("/lounge");
        Shot("62j-not-now");
        Ok(
            "modded emotes: nothing stands out for another pose",
            tip.Contains("LanternDance:animation(chairpose2,1)") && Paint.InkOf("chairpose2") != plugin.Theme.Accent,
            tip
        );
        Open("/changepose");
        tip = Tip("/changepose");
        Shot("62k-poses");
        Ok(
            "modded emotes: all poses, and the next one stands out",
            tip.Contains("LanternDance:animation(defaultpose,1,2)")
                && tip.Contains("CosyChair:animation(pose4,chairpose1)")
                && Paint.InkOf("2)") == plugin.Theme.Accent
                && Paint.InkOf("defaultpose") != plugin.Theme.Accent,
            $"{tip} {Paint.InkOf("2)"):x} {plugin.Theme.Accent:x}"
        );
        Open("lantern");
        var found = See();
        Ok("modded emotes: found by the mod's name", found.Contains("/dance") && !found.Contains("/bow"), found);
        Open("wave");
        Ok(
            "modded emotes: marked without knowing the mod",
            Tip("/wave") is var w && w.Contains("Modded:animation") && w.Contains("Right-clicktofavourite"),
            w
        );
        Open("bow");
        Ok("modded emotes: not for one that nothing changes", !Tip("/bow").Contains("Modded"));
        Open();
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Shot("62g-modded-list");

        poses = poses with { Chair = 2 };
        TestModdedTyped(() => time += TimeSpan.FromSeconds(31), () => asked);
        plugin.Config.ModdedEmotes = false;
        Open("dance");
        Ok("modded emotes: can be switched off", !Tip("/dance").Contains("Modded"));
        plugin.Config.ModdedEmotes = true;
        now = null;
        Open("dance");
        Ok("modded emotes: nothing without Penumbra", !Tip("/dance").Contains("Modded") && asked == 3, asked);
        Press(ImGuiKey.Escape);
        Frames(3);
        Murmur.Plugin.ReadMods = read;
        Murmur.Game.Postures.Now = postures;
        plugin.ModdedEmotes.Now = () => DateTime.UtcNow;
    }
}
