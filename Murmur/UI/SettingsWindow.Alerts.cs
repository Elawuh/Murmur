using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void Flashing(Configuration c)
    {
        Check("Flash on tell", ref c.FlashTells, "Until you look.");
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
            Label("Window flash");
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

        Check("Wait out fights and cutscenes", ref c.CalmFlash, "The numbers still count up.");
        Check("Flash taskbar on tell", ref c.FlashTaskbar, "When tabbed out.");
    }

    private void Previews(Configuration c)
    {
        Check("Message previews", ref c.Previews, "For tabs that aren't open.");
        Check("Bubbles on minimised popouts", ref c.SpeechBubbles);
        if (c.Previews || c.SpeechBubbles)
        {
            using var indent = ImRaii.PushIndent();
            var seconds = (int)c.PreviewSeconds;
            Slider("Show for", ref seconds, 3, 60, "%d seconds");
            c.PreviewSeconds = seconds;
            Slider("Max at once", ref c.PreviewMax, 1, 8, "%d");
            Check("Hold in fights and cutscenes", ref c.CalmPreviews, "They show afterwards.");
            if (c.CalmPreviews)
            {
                using var further = ImRaii.PushIndent();
                Check("Tells too", ref c.CalmTells);
            }
        }

        Check("Duty pops and ready checks", ref c.CallPreviews);
    }

    private void Missed(Configuration c)
    {
        Waiting(c);
        Check("Count Home while minimised", ref c.CountHome, "Tells always count.");
    }

    // With the tells as well.
    private void Waiting(Configuration c)
    {
        Check("Mark unanswered tells", ref c.MarkUnanswered, "Right-click the tab to clear.");
        Check("Show what you missed while AFK", ref c.CatchUp, "Tells, mentions and favourites.", () =>
        {
            if (!c.CatchUp)
                plugin.CatchUp.Clear();
        });
    }

    private void Notices(Configuration c)
    {
        PartyChanges(c);
        Check("Tell me about updates", ref c.UpdateNotice, "Checks every few hours.");
        Check("Show what's new", ref c.UpdateNotes, "In Alerts, after an update.");
    }
}
