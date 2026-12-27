using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.Text.Evaluator;
using Dalamud.Plugin.Services;
using Lumina;
using Lumina.Excel.Sheets;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;

public sealed class EvaluatorFake(GameData game) : ISeStringEvaluator
{
    public ReadOnlySeString Evaluate(ReadOnlySeString str, Span<SeStringParameter> p, ClientLanguage? language)
    {
        foreach (var x in str)
            if (
                x.Type == ReadOnlySePayloadType.Macro
                && x.MacroCode == MacroCode.Fixed
                && x.TryGetExpression(out _, out var k)
                && k.TryGetUInt(out var key)
            )
                return game.GetExcelSheet<Completion>()!.GetRow(key).Text;
        return str;
    }

    public ReadOnlySeString Evaluate(ReadOnlySeStringSpan str, Span<SeStringParameter> p, ClientLanguage? language) =>
        Evaluate(new ReadOnlySeString(str), p, language);

    public ReadOnlySeString EvaluateMacroString(string s, Span<SeStringParameter> p, ClientLanguage? language) =>
        throw new NotSupportedException();

    public ReadOnlySeString EvaluateMacroString(ReadOnlySpan<byte> s, Span<SeStringParameter> p, ClientLanguage? language) =>
        throw new NotSupportedException();

    public ReadOnlySeString EvaluateFromAddon(uint id, Span<SeStringParameter> p, ClientLanguage? language) =>
        throw new NotSupportedException();

    public ReadOnlySeString EvaluateFromLobby(uint id, Span<SeStringParameter> p, ClientLanguage? language) =>
        throw new NotSupportedException();

    public ReadOnlySeString EvaluateFromLogMessage(uint id, Span<SeStringParameter> p, ClientLanguage? language) =>
        throw new NotSupportedException();

    public string EvaluateActStr(ActionKind kind, uint id, ClientLanguage? language) => throw new NotSupportedException();

    public string EvaluateObjStr(ObjectKind kind, uint id, ClientLanguage? language) => throw new NotSupportedException();
}
