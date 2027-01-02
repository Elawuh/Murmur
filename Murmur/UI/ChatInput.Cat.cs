using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Text;

namespace Murmur.UI;

public sealed partial class ChatInput
{
    private const float FirstStep = 6,
        ThanksFor = 15;

    // Off in tests, where a cat would walk through the pictures.
    public static bool Strolls = true;

    private float walked = -FirstStep;
    private DateTime thanks;
    private readonly PetCat pet = new();

    // Once, the first time there are cat modes. They are a setting like any other after that.
    private bool CatIsOut =>
        own is null
        && !Big
        && Strolls
        && (plugin.Config.CatsFound ? plugin.Config is { CatStays: true, InDutyLayout: false } : walked >= 0);

    private void WaitForCat()
    {
        if (own is null && !Big && Strolls && walked < 0 && plugin.Config is { CatsFound: false, InDutyLayout: false })
            walked += Math.Min(0.1f, ImGui.GetIO().DeltaTime);
    }

    private void CatSettings(float x)
    {
        ImGui.SetCursorPosX(x);
        if (!ImGui.SmallButton("Cat settings"))
            return;
        plugin.Settings.OpenAt("Text box", "Cat mode");
        thanks = default;
    }

    // Walks along the text box and back.
    private void DrawCat(float width, float alpha)
    {
        var t = plugin.Theme;
        var (row, cursor) = (ImGui.GetCursorScreenPos(), ImGui.GetCursorPos());
        var size = new Vector2(UI.Draw.Size("~=^.^=").X, ImGui.GetTextLineHeight());
        var way = width + size.X;
        var gone = walked * UI.Draw.Px(34);
        if (gone > way * 2)
        {
            Found();
            return;
        }

        var back = gone > way;
        var x = (back ? (way * 2) - gone : gone) - size.X;
        var at = new Vector2(row.X + x, row.Y + RowHeight - size.Y + UI.Draw.Px(1));
        var list = ImGui.GetWindowDrawList();
        list.PushClipRect(row, row + new Vector2(width, RowHeight + UI.Draw.Px(2)), true);
        ImGui.SetCursorScreenPos(at);
        var caught = ImGui.InvisibleButton("cat", size);
        // It waits for a hand.
        var near = ImGui.IsItemHovered();
        if (near)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        else
            walked += Math.Min(0.1f, ImGui.GetIO().DeltaTime);
        var tail = (int)(walked * 3) % 2 == 0 ? "~" : "-";
        var face = near ? "=^o^=" : "=^.^=";
        UI.Draw.Text(at, Theme.Alpha(t.Accent, alpha), back ? face + tail : tail + face);
        list.PopClipRect();
        ImGui.SetCursorPos(cursor);
        if (!caught)
            return;
        thanks = DateTime.UtcNow.AddSeconds(ThanksFor);
        Found();
    }

    public void CatSees(string what)
    {
        if (plugin.Config.CatStays)
            pet.Sees(what);
    }

    // The one that stays.
    private void DrawPet(float width, float alpha)
    {
        var t = plugin.Theme;
        var (row, cursor) = (ImGui.GetCursorScreenPos(), ImGui.GetCursorPos());
        var (looks, sign) = (pet.Looks, pet.Sign);
        var (wide, all) = (UI.Draw.Size(looks).X, UI.Draw.Size(looks + sign).X);
        var tall = ImGui.GetTextLineHeight();
        var at = new Vector2(
            row.X + Math.Max(0, Math.Min(pet.X, width - all)),
            row.Y + RowHeight - tall + UI.Draw.Px(1) - (pet.Up * UI.Draw.Px(5))
        );
        ImGui.SetCursorScreenPos(at);
        if (ImGui.InvisibleButton("cat", new Vector2(Math.Max(1, wide), tall)))
            pet.Click();
        var hand = ImGui.IsItemHovered();
        if (hand)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        ImGui.SetCursorPos(cursor);

        var list = ImGui.GetWindowDrawList();
        list.PushClipRect(row, row + new Vector2(width, RowHeight + UI.Draw.Px(2)), true);
        UI.Draw.Text(at, Theme.Alpha(t.Accent, alpha), looks);
        if (sign.Length > 0)
            UI.Draw.Text(at + new Vector2(all - UI.Draw.Size(sign).X, 0), Theme.Alpha(t.Dim, alpha), sign);
        if (pet.Prey is { } prey)
            UI.Draw.Text(new Vector2(row.X + prey - UI.Draw.Size(PetCat.Mouse).X, at.Y), Theme.Alpha(t.Dim, alpha), PetCat.Mouse);
        if (pet.Says is { Length: > 0 } says)
            Bubble(says, at.X, at.X + wide, row, width, alpha);
        list.PopClipRect();
        pet.Step(Math.Min(0.1f, ImGui.GetIO().DeltaTime), width - UI.Draw.Size("~=^.^= zz").X, UI.Draw.Px(34), hand);
    }

    // To the right of it, or to the left where there is no room.
    private void Bubble(string says, float from, float to, Vector2 row, float width, float alpha)
    {
        var (t, list) = (plugin.Theme, ImGui.GetWindowDrawList());
        var (tip, high) = (UI.Draw.Px(5), RowHeight - UI.Draw.Px(1));
        var box = new Vector2(UI.Draw.Size(says, true).X + UI.Draw.Px(12), high);
        var right = to + tip + box.X + UI.Draw.Px(3) <= row.X + width;
        var at = new Vector2(right ? to + tip + UI.Draw.Px(3) : from - tip - UI.Draw.Px(3) - box.X, row.Y);
        var (colour, middle) = (Theme.Alpha(t.Accent, alpha), at.Y + (high / 2));
        list.AddRectFilled(at, at + box, colour, high / 2);
        var edge = right ? at.X + UI.Draw.Px(3) : at.X + box.X - UI.Draw.Px(3);
        var point = right ? at.X - tip : at.X + box.X + tip;
        list.AddTriangleFilled(
            new Vector2(edge, middle - UI.Draw.Px(3)),
            new Vector2(edge, middle + UI.Draw.Px(4)),
            new Vector2(point, middle + UI.Draw.Px(4)),
            colour
        );
        UI.Draw.Centred(at, box, Theme.Alpha(t.On, alpha), says, true);
    }

    private void Found()
    {
        plugin.Config.CatsFound = true;
        plugin.Save();
    }
}
