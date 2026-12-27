using System.Text;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using Lumina.Text;
using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;

namespace Murmur.Text;

public sealed record Phrase(string Text, string Group, uint GroupId, uint Key, bool IsCommand)
{
    public string Token => $"«{Text}»";
}

public sealed class AutoTranslate
{
    private readonly Dictionary<string, Phrase> byText = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<Phrase> All { get; }

    public AutoTranslate(ExcelModule excel, Func<ReadOnlySeString, string> evaluate)
    {
        var list = new List<Phrase>();
        var rows = excel.GetSheet<Completion>().ToList();
        var titles = new Dictionary<ushort, string>();
        foreach (var r in rows)
            if (r.GroupTitle.ExtractText() is { Length: > 0 } t)
                titles.TryAdd(r.Group, t);

        foreach (var r in rows)
        {
            var title = titles.GetValueOrDefault(r.Group, "");
            var table = r.LookupTable.IsEmpty ? "" : evaluate(r.LookupTable);
            if (table is "" or "@")
            {
                if (r.Text.ExtractText() is { Length: > 0 } text)
                    list.Add(new(text, title, r.Group, r.RowId, false));
            }
            else if (table != "#")
            {
                try
                {
                    AddTable(excel, list, table, title, r.Group);
                }
                catch (Exception)
                { /* a table this version doesn't know: skip it, keep the rest */
                }
            }
        }

        All = list;
        foreach (var p in list)
            byText.TryAdd(p.Text, p);
    }

    // Reads "Sheet[1-5,7,col-2,noun]": which rows of another sheet belong to this group.
    private static void AddTable(ExcelModule excel, List<Phrase> list, string table, string title, uint group)
    {
        var open = table.IndexOf('[');
        var name = open < 0 ? table : table[..open];
        var col = 0;
        var ranges = new List<(uint From, uint To)>();
        if (open >= 0)
        {
            foreach (
                var part in table[(open + 1)..]
                    .TrimEnd(']')
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            )
            {
                if (part == "noun")
                    continue;
                if (part.StartsWith("col-", StringComparison.Ordinal))
                {
                    if (int.TryParse(part[4..], out var c) && ranges.Count == 0)
                        col = c;
                    continue;
                }
                var dash = part.IndexOf('-');
                if (dash < 0)
                {
                    if (uint.TryParse(part, out var one))
                        ranges.Add((one, one));
                }
                else if (uint.TryParse(part[..dash], out var a) && uint.TryParse(part[(dash + 1)..], out var b))
                    ranges.Add((a, b));
            }
        }

        var isCommand = name == "TextCommand";
        foreach (var row in excel.GetSheet<RawRow>(null, name))
        {
            if (ranges.Count > 0 && !ranges.Exists(x => row.RowId >= x.From && row.RowId <= x.To))
                continue;
            if (row.ReadStringColumn(col).ExtractText() is { Length: > 0 } text)
                list.Add(new(text, title, group, row.RowId, isCommand));
        }
    }

    public bool TryGet(string text, out Phrase phrase) => byText.TryGetValue(text.Trim(), out phrase!);

    public static byte[] Encode(Phrase p) =>
        new SeStringBuilder()
            .BeginMacro(MacroCode.Fixed)
            .AppendUIntExpression(p.GroupId - 1)
            .AppendUIntExpression(p.Key)
            .EndMacro()
            .ToArray();

    public IEnumerable<(string Text, Phrase? Phrase)> Parse(string text)
    {
        var from = 0;
        for (var i = text.IndexOf('«'); i >= 0; i = text.IndexOf('«', i + 1))
        {
            var end = text.IndexOf('»', i);
            if (end < 0)
                break;
            if (!TryGet(text[(i + 1)..end], out var p))
                continue;
            if (i > from)
                yield return (text[from..i], null);
            yield return (text[i..(end + 1)], p);
            from = i = end + 1;
            if (i >= text.Length)
                break;
            i--;
        }

        if (from < text.Length)
            yield return (text[from..], null);
    }

    public byte[] Encode(string text, Func<string, byte[]> clean)
    {
        using var ms = new MemoryStream();
        foreach (var (t, p) in Parse(text))
            ms.Write(p is null ? clean(t) : Encode(p));
        return ms.ToArray();
    }

    public int Measure(string text) => Encode(text, Encoding.UTF8.GetBytes).Length;

    public IEnumerable<Phrase> Search(string q)
    {
        if (q.Length == 0)
            return All.Where(p => !p.IsCommand);
        var starts = All.Where(p => p.Text.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.IsCommand)
            .ThenBy(p => p.Text.Length);
        var words = All.Where(p =>
                !p.Text.StartsWith(q, StringComparison.OrdinalIgnoreCase) && p.Text.Contains(" " + q, StringComparison.OrdinalIgnoreCase)
            )
            .OrderBy(p => p.Text.Length);
        return starts.Concat(words);
    }
}
