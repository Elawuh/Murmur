using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace Murmur.UI;

public sealed partial class SettingsWindow
{
    private bool codeShown;

    private void Browser(Configuration c)
    {
        Check("Chat in a browser", ref c.Web, "On this PC or your phone.");
        ImGui.SameLine();
        ImGui.TextDisabled("Experimental");
        if (!c.Web)
            return;
        using var indent = ImRaii.PushIndent();
        Check("Other devices on my network", ref c.WebAtHome, "When off, only this PC.");
        Check("Allow sending", ref c.WebSends);

        Label("Port");
        ImGui.SetNextItemWidth(UI.Draw.Px(110));
        ImGui.InputInt("##port", ref port, 0);
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            c.WebPort = Math.Clamp(port, Web.WebChat.LeastPort, Web.WebChat.MostPort);
            plugin.Save();
        }

        if (!ImGui.IsItemActive())
            port = c.WebPort;

        if (plugin.Web.Problem.Length > 0)
        {
            using var red = ImRaii.PushColor(ImGuiCol.Text, plugin.Theme.Accent);
            ImGui.TextWrapped(plugin.Web.Problem);
            return;
        }

        if (!plugin.Web.Running)
            return;
        Label("Address");
        if (DateTime.UtcNow > addressesAt)
            (addresses, addressesAt) = (plugin.Web.Addresses(), DateTime.UtcNow.AddSeconds(5));
        if (addresses.Count == 0)
            ImGui.TextDisabled("This PC isn't on a network");
        foreach (var (i, address) in addresses.Index())
        {
            if (i > 0)
                Label("");
            ImGui.TextUnformatted(address);
            ImGui.SameLine();
            if (ImGui.SmallButton("Copy##" + address))
                UI.Draw.Copy(address);
        }

        if (c.WebAtHome)
            ImGui.TextDisabled("On a phone, you can add it to the home screen from the browser's menu.");
        Label("Passcode");
        ImGui.TextUnformatted(codeShown ? c.WebCode : "••••-••••");
        ImGui.SameLine();
        if (ImGui.SmallButton("Copy##code"))
            UI.Draw.Copy(c.WebCode);
        ImGui.SameLine();
        if (ImGui.SmallButton(codeShown ? "Hide##code" : "Show##code"))
            codeShown = !codeShown;
        ImGui.SameLine();
        if (ImGui.SmallButton("New one"))
            plugin.Web.NewCode();
        if (ImGui.IsItemHovered())
            UI.Draw.Tip("Signs everyone out");
        if (plugin.Web.Browsers is > 0 and var n)
        {
            Label("Signed in");
            ImGui.TextUnformatted(n == 1 ? "1 browser" : $"{n} browsers");
            ImGui.SameLine();
            if (ImGui.SmallButton("Sign out"))
                plugin.Web.SignOutAll();
        }

        ImGui.TextDisabled(
            "Whoever has the passcode can read your chat"
                + (c.WebSends ? " and write as you." : ".")
                + (
                    c.WebAtHome
                        ? "\nIt isn't encrypted, so only use it on a network you trust.\nIf Windows asks, allow private networks only."
                        : ""
                )
        );
    }

    private int port;
    private List<string> addresses = [];
    private DateTime addressesAt;
}
