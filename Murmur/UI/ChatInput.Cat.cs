using System.Numerics;
using Dalamud.Bindings.ImGui;
using Murmur.Core;
using Murmur.Text;

namespace Murmur.UI;

public sealed partial class ChatInput
{
    private const int MostWalks = 3;
    private const float FirstStep = 1.5f,
        PeekFor = 2.6f,
        ThanksFor = 15;

    // Off in tests, where a cat would walk through the pictures.
    public static bool Strolls = true;

    private float walked = -FirstStep,
        arrived;
    private bool typedIn,
        rested;
    private DateTime thanks;
    private readonly PetCat pet = new();

    private bool PetIsOut => plugin.Config is { CatsFound: true, CatStays: true };

    // Shows that there are cat modes. They are a setting like any other after the first time.
    private bool Strays => !rested && plugin.Config is { CatCaught: false, CatStays: false, CatMode: CatMode.Off, CatWalks: < MostWalks };

    private bool CatIsOut => own is null && !Big && Strolls && !plugin.Config.InDutyLayout && (PetIsOut || (Strays && walked >= 0));

    // Someone who types is looking.
    private void WaitForCat(float alpha)
    {
        if (!PetIsOut)
            arrived = 0;
        if (own is null && !Big && Strolls && Strays && typedIn && walked < 0 && !plugin.Config.InDutyLayout)
            Walk(alpha);
    }

    // Not while the chat has faded away, where nobody would see it.
    private void Walk(float alpha)
    {
        if (alpha > 0.6f)
            walked += Math.Min(0.1f, ImGui.GetIO().DeltaTime);
    }

    private void CatGoesHome() => (walked, arrived, typedIn, rested) = (-FirstStep, 0, false, false);

    private void CatSettings(float x)
    {
        ImGui.SetCursorPosX(x);
        if (!ImGui.SmallButton("Cat settings"))
            return;
        plugin.Settings.OpenAt("Text box", "Cat mode");
        thanks = default;
    }

    // How much of it is above the text box: first only the ears and eyes, down again, and then it hops out.
    private static float Peek(float time)
    {
        static float Between(float from, float to, float part) => from + ((to - from) * Math.Clamp(part, 0, 1));
        return time switch
        {
            < 1.3f => Between(0, 0.7f, time / 0.4f),
            < 1.9f => Between(0.7f, 0.2f, (time - 1.3f) / 0.15f),
            < PeekFor => Between(0.2f, 1, (time - 1.9f) / 0.25f) + (MathF.Sin(Math.Clamp((time - 1.9f) / 0.6f, 0, 1) * MathF.PI) * 0.25f),
            _ => 1,
        };
    }

    // Comes up from behind the text box, walks along it and back.
    private void DrawCat(float width, float alpha)
    {
        var t = plugin.Theme;
        var (row, cursor) = (ImGui.GetCursorScreenPos(), ImGui.GetCursorPos());
        var size = new Vector2(UI.Draw.Size("~=^.^=").X, ImGui.GetTextLineHeight());
        var way = width + size.X;
        var gone = size.X + (width * 0.3f) + (Math.Max(0, walked - PeekFor) * UI.Draw.Px(34));
        var (peeks, up) = (walked < PeekFor, Peek(walked));
        if (gone > way * 2)
        {
            plugin.Config.CatWalks++;
            rested = true;
            Found();
            return;
        }

        var back = gone > way;
        var x = (back ? (way * 2) - gone : gone) - size.X;
        var at = new Vector2(row.X + x, row.Y + RowHeight - (size.Y * up) + UI.Draw.Px(1));
        var list = ImGui.GetWindowDrawList();
        // What is below that is behind the text box.
        list.PushClipRect(row, row + new Vector2(width, RowHeight + (peeks ? 0 : UI.Draw.Px(2))), true);
        ImGui.SetCursorScreenPos(at);
        var caught = ImGui.InvisibleButton("cat", size with { Y = Math.Max(1, size.Y * Math.Min(1, up)) });
        // It waits for a hand.
        var near = ImGui.IsItemHovered();
        if (near)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        else
            Walk(alpha);
        var tail = (int)(walked * 3) % 2 == 0 ? "~" : "-";
        var face = near || (peeks && walked > 1.9f) ? "=^o^=" : "=^.^=";
        if (peeks)
            tail = " ";
        UI.Draw.Text(at, Theme.Alpha(t.Accent, alpha), back ? face + tail : tail + face);
        list.PopClipRect();
        ImGui.SetCursorPos(cursor);
        if (!caught)
            return;
        thanks = DateTime.UtcNow.AddSeconds(ThanksFor);
        plugin.Config.CatCaught = true;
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
        // It comes out the same way, once a login.
        var peeks = arrived < PeekFor;
        if (arrived == 0)
            pet.Appear(width * 0.3f);
        var (looks, sign) = peeks ? (arrived > 1.9f ? "=^o^=" : "=^.^=", "") : (pet.Looks, pet.Sign);
        var (wide, all) = (UI.Draw.Size(looks).X, UI.Draw.Size(looks + sign).X);
        var tall = ImGui.GetTextLineHeight();
        var at = new Vector2(
            row.X + Math.Max(0, Math.Min(pet.X, width - all)),
            row.Y + RowHeight - (tall * Peek(arrived)) + UI.Draw.Px(1) - (pet.Up * UI.Draw.Px(5))
        );
        ImGui.SetCursorScreenPos(at);
        if (ImGui.InvisibleButton("cat", new Vector2(Math.Max(1, wide), Math.Max(1, tall * Math.Min(1, Peek(arrived))))))
            pet.Click();
        var hand = ImGui.IsItemHovered();
        if (hand)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        ImGui.SetCursorPos(cursor);

        var list = ImGui.GetWindowDrawList();
        list.PushClipRect(row, row + new Vector2(width, RowHeight + (peeks ? 0 : UI.Draw.Px(2))), true);
        UI.Draw.Text(at, Theme.Alpha(t.Accent, alpha), looks);
        if (sign.Length > 0)
            UI.Draw.Text(at + new Vector2(all - UI.Draw.Size(sign).X, 0), Theme.Alpha(t.Dim, alpha), sign);
        if (pet.Prey is { } prey)
            UI.Draw.Text(new Vector2(row.X + prey - UI.Draw.Size(PetCat.Mouse).X, at.Y), Theme.Alpha(t.Dim, alpha), PetCat.Mouse);
        if (pet.Says is { Length: > 0 } says)
            Bubble(says, at.X, at.X + wide, row, width, alpha);
        list.PopClipRect();
        if (peeks)
        {
            if (alpha > 0.6f)
                arrived += Math.Min(0.1f, ImGui.GetIO().DeltaTime);
            return;
        }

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
