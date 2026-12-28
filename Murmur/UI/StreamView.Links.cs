using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class StreamView
{
    private const int LongestShown = 300;
    private string link = "";
    private bool askLink;

    private void OpenLink(string url)
    {
        if (plugin.Config.AskLinks)
            (link, askLink) = (url, true);
        else
            UI.Draw.OpenLink(url);
    }

    private void AskLink()
    {
        var name = "link" + id;
        if (askLink)
        {
            ImGui.OpenPopup(name);
            askLink = false;
        }

        using var style = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(12), UI.Draw.Px(10)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(6)));
        using var popup = ImRaii.Popup(name);
        if (!popup)
            return;
        var t = plugin.Theme;
        var (site, warning) = WebLink.Read(link);
        using (ImRaii.TextWrapPos(UI.Draw.Px(300)))
        {
            ImGui.TextUnformatted(site.Length > 0 ? "Open this site in your browser?" : "Can't open this link");
            using (ImRaii.PushColor(ImGuiCol.Text, t.Accent))
                if (site.Length > 0)
                    ImGui.TextUnformatted(site);
            using (ImRaii.PushColor(ImGuiCol.Text, t.Dim))
                ImGui.TextUnformatted(link.Length > LongestShown ? link[..LongestShown] + "..." : link);
            using (ImRaii.PushColor(ImGuiCol.Text, t.Colour(Convs.Alerts)))
                if (warning.Length > 0)
                    ImGui.TextUnformatted(warning);
        }

        if (site.Length > 0)
        {
            if (ImGui.Button("Open"))
            {
                UI.Draw.OpenLink(link);
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
        }

        if (ImGui.Button("Copy link"))
        {
            UI.Draw.Copy(link);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
            ImGui.CloseCurrentPopup();
    }
}
