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
        var (dance, wave, bow) = (Named("/dance"), Named("/wave"), Named("/bow"));
        string Named(string command) => emotes.First(e => e.Command == command).Name;
        static ModdedEmotes.Mod Mod(string name, int priority, params string[] emotes) =>
            new(name, priority, i => emotes.Contains(i[ModdedEmotes.Mark.Length..]));
        var asked = 0;
        ModdedEmotes.Mods? now = new(
            [ModdedEmotes.Mark + dance, ModdedEmotes.Mark + wave, "Plain Robe"],
            [Mod("Slow Waltz", 1, dance, bow), Mod("Lantern Dance", 5, dance)]
        );
        var (read, time) = (Murmur.Plugin.ReadMods, DateTime.UtcNow);
        Murmur.Plugin.ReadMods = () =>
        {
            asked++;
            return now;
        };
        plugin.ModdedEmotes.Now = () => time;
        void Open(string find = "")
        {
            Press(ImGuiKey.Escape);
            Frames(3);
            picker.Open();
            Frames(6);
            var at = LineOf("Emotes");
            ClickOn(at.X + 6, at.Y + 9);
            Frames(3);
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
            "modded emotes: by the mod that wins",
            tip.Contains("ModdedbyLanternDance") && !tip.Contains("SlowWaltz") && tip.Contains("Right-clicktofavourite"),
            tip
        );
        Ok("modded emotes: asked once, however much is typed", asked == 1, asked);
        Open("lantern");
        var found = See();
        Ok("modded emotes: found by the mod's name", found.Contains("/dance") && !found.Contains("/bow"), found);
        Open("wave");
        Ok("modded emotes: marked without knowing the mod", Tip("/wave") is var w && w.Contains("Modded") && !w.Contains("Moddedby"), w);
        Open("bow");
        Ok("modded emotes: not for an option that is off", !Tip("/bow").Contains("Modded"));
        Open();
        ImGui.GetIO().AddMousePosEvent(5, 5);
        Shot("62g-modded-list");

        plugin.Config.ModdedEmotes = false;
        Open("dance");
        Ok("modded emotes: can be switched off", !Tip("/dance").Contains("Modded"));
        plugin.Config.ModdedEmotes = true;
        now = null;
        Open("dance");
        Ok("modded emotes: nothing without Penumbra", !Tip("/dance").Contains("Modded") && asked == 2, asked);
        Press(ImGuiKey.Escape);
        Frames(3);
        Murmur.Plugin.ReadMods = read;
        plugin.ModdedEmotes.Now = () => DateTime.UtcNow;
    }
}
