using System.Numerics;
using Dalamud.Interface;
using Murmur.Core;

namespace Murmur.UI;

public sealed partial class ChatWindow
{
    private readonly ToolRow row;

    private IEnumerable<Tool> Tools()
    {
        if (LetsThrough)
        {
            yield return row.ClickThrough(null);
            yield break;
        }

        yield return Search.Button;
        if (Search.Finding)
        {
            yield return Search.More;
            yield break;
        }

        yield return new("hide", FontAwesomeIcon.Minus, "Hide the chat. Enter brings it back", Tuck);
        if (Small)
        {
            yield return new("full", FontAwesomeIcon.ExpandAlt, "Full chat for the rest of this duty", () => leftDuty = true) { Px = 11 };
            yield break;
        }

        yield return new("only", FontAwesomeIcon.Filter, "Show only one player", () => AskWho(Search))
        {
            Lit = Search.Only is not null,
            Colour = Search.Only is null ? plugin.Theme.Dim : plugin.Theme.Accent,
        };
        if (Search.Only is not null)
            yield break;

        if (View is not (Convs.Home or Convs.Mentions or Convs.Log or Convs.Battle) && !Convs.IsFolder(View))
            yield return new("pop", FontAwesomeIcon.ExternalLinkAlt, "Pop out", () => TogglePop(View));
        foreach (var o in row.Shared(View, Input, () => plugin.Logs.OpenLogs()))
            yield return o;
        if (!docked)
            yield return row.ClickThrough(null);
    }

    // Returns where the row starts.
    private float DrawTools(Vector2 origin, float width, float height) =>
        row.Draw(
            Tools().ToList(),
            origin,
            width,
            height,
            UI.Draw.Px(22),
            fade,
            !Search.On && !Small && !LetsThrough,
            ref plugin.Config.ToolsFolded
        );
}
