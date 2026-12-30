using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void Alerts(Configuration c)
    {
        Section("Flashing");
        Check("Flash on tell", ref c.FlashTells, "Stops when you look at it.");
        Label("Also flash for");
        if (ImGui.BeginTable("flash", 3))
        {
            string[] chats = [Convs.Party, Convs.Company, .. plugin.Linkshells, Convs.Novice, Convs.Near];
            foreach (var chat in chats.Union(c.FlashFor))
            {
                ImGui.TableNextColumn();
                var on = c.FlashFor.Contains(chat);
                if (!ImGui.Checkbox(UI.Draw.Fit(Names.Of(chat), UI.Draw.Px(120)) + "##flash" + chat, ref on))
                    continue;
                if (on)
                    c.FlashFor.Add(chat);
                else
                    c.FlashFor.Remove(chat);
                plugin.Save();
                break;
            }

            ImGui.EndTable();
        }

        if (c.FlashTells || c.FlashFor.Count > 0)
        {
            Label("Open chats");
            foreach (var (how, name) in new[] { (TellFlash.Outline, "Glow"), (TellFlash.Full, "Full window"), (TellFlash.Both, "Both") })
            {
                if (Choice(name, c.FlashWindow == how))
                {
                    c.FlashWindow = how;
                    plugin.Save();
                }

                ImGui.SameLine();
            }

            ImGui.NewLine();
        }

        Check("Wait until a fight or cutscene is over", ref c.CalmFlash, "Numbers still show.");
        Check("Flash taskbar on tell", ref c.FlashTaskbar, "When you're in another program.");
        Check("Count Home while minimised", ref c.CountHome, "Tells always count.");

        Section("Previews");
        Check("Show message previews", ref c.Previews, "For tabs you don't have open.");
        Check("Speech bubbles on minimised popouts", ref c.SpeechBubbles);
        if (c.Previews || c.SpeechBubbles)
        {
            using var indent = ImRaii.PushIndent();
            var seconds = (int)c.PreviewSeconds;
            Slider("Show for", ref seconds, 3, 60, "%d seconds");
            c.PreviewSeconds = seconds;
            Slider("Max at once", ref c.PreviewMax, 1, 8, "%d");
        }

        Check("Duty pops and ready checks", ref c.CallPreviews);
        Check("Tell me when an update is out", ref c.UpdateNotice, "Looks in the plugin list every few hours.");
        Check("What's new after an update", ref c.UpdateNotes, "In Alerts.");

        Section("Missed messages");
        Check("Mark tells you haven't answered", ref c.MarkUnanswered, "Right-click the tab if no answer is needed.");
        Check("Show what you missed after being AFK", ref c.CatchUp, "Tells, mentions and favourites.", () =>
        {
            if (!c.CatchUp)
                plugin.CatchUp.Clear();
        });

        Section("Party");
        Check("Show when someone joins or leaves", ref c.PartyChanges, "In the Party tab.");
    }
}
