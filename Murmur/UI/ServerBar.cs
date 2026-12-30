using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Murmur.Core;

namespace Murmur.UI;

// What other plugins put in the game's server info bar, and the time, in a row below the typing box.
public sealed class ServerBar(Plugin plugin)
{
    private const string More = "more";

    private readonly Dictionary<string, (SeString Text, byte[] Bytes)> encoded = [];

    public static IEnumerable<IReadOnlyDtrBarEntry> Entries => Svc.ServerBar.Entries;

    public bool Has(IReadOnlyDtrBarEntry entry) => plugin.Config.BarEntries.GetValueOrDefault(entry.Title, !entry.UserHidden);

    private List<IReadOnlyDtrBarEntry> Showing() =>
        Entries.Where(e => e.Shown && Has(e) && !string.IsNullOrWhiteSpace(e.Text?.TextValue)).ToList();

    public float Height()
    {
        var c = plugin.Config;
        return c.BarInChat && !c.InDutyLayout && (c.BarTime || Showing().Count > 0) ? UI.Draw.Px(20) : 0;
    }

    public void Draw(float width, float fade)
    {
        using var _ = plugin.Cost.Of(Part.ServerBar);
        var (h, gap, pad) = (Height(), UI.Draw.Px(12), UI.Draw.Px(10));
        var origin = ImGui.GetCursorPos();
        var (x, end) = (origin.X + pad, origin.X + width - pad);
        if (plugin.Config.BarTime)
            end -= Clock(end, origin.Y, h, fade) + gap;

        var all = Showing();
        var sizes = all.ConvertAll(e => Measure(e).X);
        var fits = 0;
        var used = 0f;
        while (fits < all.Count && x + used + sizes[fits] + (fits < all.Count - 1 ? gap + WidthOfMore(all.Count) : 0) <= end)
            used += sizes[fits++] + gap;
        for (var i = 0; i < fits; i++)
        {
            Entry(all[i], new Vector2(x, origin.Y), new Vector2(sizes[i], h), fade);
            x += sizes[i] + gap;
        }

        if (fits < all.Count)
            Rest(all.Skip(fits).ToList(), new Vector2(x, origin.Y), h, fade);
    }

    private float Clock(float end, float y, float h, float fade)
    {
        var (c, now) = (plugin.Config, DateTime.UtcNow);
        string Read(ClockKind kind) => WorldClock.Read(kind, now, c.Clock24);
        var zone = c.BarClock switch
        {
            ClockKind.Local => "LT",
            ClockKind.Server => "ST",
            _ => "ET",
        };
        var text = $"{Read(c.BarClock)} {zone}";
        var size = new Vector2(UI.Draw.Size(text, true).X, h);
        if (Spot("clock", new Vector2(end - size.X, y), size, out var at, out var colour, fade))
        {
            c.BarClock = WorldClock.Next(c.BarClock);
            plugin.SavePlaces();
        }

        if (ImGui.IsItemHovered())
            UI.Draw.Tip($"Local: {Read(ClockKind.Local)}\nServer: {Read(ClockKind.Server)}\nEorzea: {Read(ClockKind.Eorzea)}");
        UI.Draw.Text(at, colour, text, true);
        return size.X;
    }

    private void Entry(IReadOnlyDtrBarEntry entry, Vector2 local, Vector2 size, float fade)
    {
        if (Spot(entry.Title, local, size, out var at, out var colour, fade))
            Click(entry.Title, MouseClickType.Left);
        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
            Click(entry.Title, MouseClickType.Right);
        About(entry);
        if (Names.Mask.On)
            UI.Draw.Text(at, colour, Plain(entry), true);
        else
            Written(entry, ImGui.GetWindowDrawList(), at, colour);
    }

    private static float WidthOfMore(int count) => UI.Draw.Size($"+{count}", true).X;

    private void Rest(List<IReadOnlyDtrBarEntry> rest, Vector2 local, float h, float fade)
    {
        var text = $"+{rest.Count}";
        if (Spot(More, local, new Vector2(UI.Draw.Size(text, true).X, h), out var at, out var colour, fade))
            ImGui.OpenPopup(More);
        UI.Draw.Text(at, colour, text, true);

        using var style = ImRaii
            .PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(UI.Draw.Px(10), UI.Draw.Px(8)))
            .Push(ImGuiStyleVar.ItemSpacing, new Vector2(UI.Draw.Px(6), UI.Draw.Px(5)));
        using var popup = ImRaii.Popup(More);
        if (!popup)
            return;
        foreach (var entry in rest)
        {
            if (UI.Draw.Option(Plain(entry), entry.Title))
                Click(entry.Title, MouseClickType.Left);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
                Click(entry.Title, MouseClickType.Right);
            About(entry);
        }
    }

    private bool Spot(string id, Vector2 local, Vector2 size, out Vector2 at, out uint colour, float fade)
    {
        ImGui.SetCursorPos(local);
        at = ImGui.GetCursorScreenPos();
        at.Y += (size.Y - UI.Draw.Size("0", true).Y) / 2;
        var hit = ImGui.InvisibleButton("bar" + id, size);
        colour = Theme.Alpha(ImGui.IsItemHovered() ? plugin.Theme.Ink : plugin.Theme.Dim, fade);
        return hit;
    }

    private static string Plain(IReadOnlyDtrBarEntry entry) => Names.Mask.Text(entry.Text!.TextValue, Mask.Kind.Event);

    private static void About(IReadOnlyDtrBarEntry entry)
    {
        if (ImGui.IsItemHovered() && entry.Tooltip?.TextValue is { Length: > 0 } tip)
            UI.Draw.Tip(Names.Mask.Text(tip, Mask.Kind.Event));
    }

    private Vector2 Measure(IReadOnlyDtrBarEntry entry) =>
        Names.Mask.On ? UI.Draw.Size(Plain(entry), true) : Written(entry, default(ImDrawListPtr), default, 0);

    private Vector2 Written(IReadOnlyDtrBarEntry entry, ImDrawListPtr on, Vector2 at, uint colour)
    {
        var text = entry.Text!;
        if (!encoded.TryGetValue(entry.Title, out var known) || known.Text != text)
            encoded[entry.Title] = known = (text, text.Encode());
        using var font = UI.Draw.Small();
        return ImGuiHelpers
            .SeStringWrapped(
                known.Bytes,
                new SeStringDrawParams
                {
                    EdgeColor = 0,
                    TargetDrawList = on,
                    Font = ImGui.GetFont(),
                    FontSize = ImGui.GetFontSize(),
                    ScreenOffset = at,
                    Color = colour | 0xFF000000,
                    Opacity = (colour >> 24) / 255f,
                    WrapWidth = float.MaxValue,
                    ThemeIndex = plugin.Theme.Light ? 1 : 0,
                }
            )
            .Size;
    }

    // Looked up again by its name, since its plugin may be gone by then.
    private static void Click(string title, MouseClickType type)
    {
        var io = ImGui.GetIO();
        var click = new DtrInteractionEvent
        {
            ClickType = type,
            Position = io.MousePos,
            ModifierKeys =
                (io.KeyCtrl ? ClickModifierKeys.Ctrl : 0)
                | (io.KeyAlt ? ClickModifierKeys.Alt : 0)
                | (io.KeyShift ? ClickModifierKeys.Shift : 0),
        };
        Svc.Framework.RunOnTick(() =>
        {
            try
            {
                Entries.FirstOrDefault(e => e.Title == title)?.OnClick?.Invoke(click);
            }
            catch (Exception e)
            {
                Svc.Log.Warning(e, "The server bar entry \"{Title}\" failed when clicked", title);
            }
        });
    }
}
