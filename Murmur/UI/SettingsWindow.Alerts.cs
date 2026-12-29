using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private void Alerts(Configuration c)
    {
        Section("Flashing");
        Check("Flash on tell", ref c.FlashTells, "Its tab, and the window if it's open. Stops when you open it or point at it.");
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
            foreach (var (how, name) in new[] { (TellFlash.Outline, "Outline"), (TellFlash.Full, "Full window"), (TellFlash.Both, "Both") })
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

        Check("Flash taskbar on tell", ref c.FlashTaskbar, "When you're in another program.");
        Check("Count Home while minimised", ref c.CountHome, "On the minimised button. Tells are always counted.");

        Section("Previews");
        Check("Show message previews", ref c.Previews, "Above the chat, for tabs you don't have open.");
        if (c.Previews)
        {
            using var indent = ImRaii.PushIndent();
            var seconds = (int)c.PreviewSeconds;
            Slider("Show for", ref seconds, 3, 60, "%d seconds");
            c.PreviewSeconds = seconds;
            Slider("Max at once", ref c.PreviewMax, 1, 8, "%d");
        }

        Check("Duty pops and ready checks", ref c.CallPreviews);

        Section("Party");
        Check("Show when someone joins or leaves", ref c.PartyChanges, "In the Party tab.");
    }
}
