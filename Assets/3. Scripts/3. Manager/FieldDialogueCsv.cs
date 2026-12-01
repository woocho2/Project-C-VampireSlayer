using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

internal readonly struct FieldDialogueLine
{
    internal readonly string Speaker;
    internal readonly string Text;

    internal FieldDialogueLine(string speaker, string text)
    {
        Speaker = speaker;
        Text = text;
    }
}

internal static class FieldDialogueCsv
{
    internal static FieldDialogueLine[] ReadDialogue(string csv, string dialogueId)
    {
        var lines = new SortedDictionary<int, FieldDialogueLine>();
        int position = csv.Length > 0 && csv[0] == '\uFEFF' ? 1 : 0;
        var header = ReadRow(csv, ref position);
        if (header.Count != 4 || header[0] != "dialogue_id" || header[1] != "line_order" ||
            header[2] != "speaker" || header[3] != "text")
        {
            throw new FormatException("CSV 첫 행은 dialogue_id,line_order,speaker,text여야 합니다.");
        }

        int rowNumber = 1;
        while (position < csv.Length)
        {
            rowNumber++;
            var row = ReadRow(csv, ref position);
            if (row.Count == 1 && string.IsNullOrWhiteSpace(row[0])) continue;
            if (row.Count != 4) throw new FormatException($"CSV {rowNumber}번째 레코드는 열이 4개여야 합니다.");
            if (!string.Equals(row[0].Trim(), dialogueId, StringComparison.Ordinal)) continue;

            if (!int.TryParse(row[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int order) || order < 1)
                throw new FormatException($"CSV {rowNumber}번째 레코드의 line_order는 양의 정수여야 합니다.");
            if (lines.ContainsKey(order))
                throw new FormatException($"대화 ID '{dialogueId}'에 line_order {order}가 중복됩니다.");
            if (string.IsNullOrWhiteSpace(row[3]))
                throw new FormatException($"CSV {rowNumber}번째 레코드에 대사(text)가 비어 있습니다.");

            lines.Add(order, new FieldDialogueLine(row[2].Trim(), row[3]));
        }

        var sortedLines = new FieldDialogueLine[lines.Count];
        lines.Values.CopyTo(sortedLines, 0);
        return sortedLines;
    }

    private static List<string> ReadRow(string csv, ref int position)
    {
        var fields = new List<string>(4);
        while (true)
        {
            fields.Add(ReadField(csv, ref position));
            if (position == csv.Length) return fields;

            char delimiter = csv[position++];
            if (delimiter == ',') continue;
            if (delimiter == '\r' && position < csv.Length && csv[position] == '\n') position++;
            return fields;
        }
    }

    private static string ReadField(string csv, ref int position)
    {
        if (position == csv.Length || csv[position] != '"')
        {
            int start = position;
            while (position < csv.Length && !IsDelimiter(csv[position]))
            {
                if (csv[position] == '"') throw new FormatException("따옴표를 포함한 CSV 값은 따옴표로 감싸야 합니다.");
                position++;
            }
            return csv.Substring(start, position - start);
        }

        position++;
        var field = new StringBuilder();
        while (position < csv.Length)
        {
            char value = csv[position++];
            if (value != '"')
            {
                field.Append(value);
                continue;
            }
            if (position == csv.Length || IsDelimiter(csv[position])) return field.ToString();
            if (csv[position++] != '"') throw new FormatException("CSV의 닫는 따옴표 뒤에 구분자가 필요합니다.");
            field.Append('"');
        }
        throw new FormatException("CSV 값의 닫는 따옴표가 없습니다.");
    }

    private static bool IsDelimiter(char value) => value == ',' || value == '\r' || value == '\n';
}

