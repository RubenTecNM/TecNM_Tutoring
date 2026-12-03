using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using static TecNM.Api.Modules.Metrics.CoordinatorWorkbookDocuments;

namespace TecNM.Api.Modules.Metrics;

internal static class CoordinatorWorksheetFields
{
    private static readonly string[] Activities =
        ["no", "tutorName", "career", "semester", "totalStudents", "anforas", "encuestaSocioemocional", "colectaPanales",
            "concluyoCurso", "donacionJuguetes", "studentsCompleted", "muralesTapitas"];
    private static readonly string[] Advisors =
        ["no", "teacherName", "subjects", "career", "hours", "planTrabajo", "feb", "mar", "abr", "may", "jun"];
    private static readonly string[] Groups =
        ["no", "tutorName", "career", "semester", "totalStudents", "planTrabajo", "infDiagnostico", "infFeb",
            "infMar", "infAbr", "infMay", "infFinal", "evalTutor", "failurePercent", "r1", "r2", "r3", "r4", "groupName"];
    private static readonly string[] Programs =
        ["programName", "semester", "tutorsCount", "trainedTutorsCount", "groupAttended", "individualAttended",
            "virtualAttended", "peerAttended", "plenaryAttended", "businessAttended", "definitiveDropout",
            "temporaryDropout", "workshopsCount", "failureRate", "lagRate", "dropoutRate", "terminalEfficiency",
            "referredCount", "sp", "ss", "ad", "bm", "bt", "ba", "aa", "apaa", "asCount"];
    private static readonly string[] Students =
        ["studentName", "controlNumber", "groupAttended", "individualAttended", "definitiveDropout",
            "temporaryDropout", "failureRate", "dropoutRate", "terminalEfficiency", "referredCount",
            "sp", "ss", "ad", "bm", "bt", "ba", "aa", "apaa"];

    internal static void Fill(XDocument document, CoordinatorWorkbookTab tab)
    {
        var sheet = new CoordinatorWorksheet(document.Root!);
        var data = tab.TabPayload;
        var rows = Items(data, "rows");
        var header = Field(data, "header");
        if (tab.TabKey is "hoja1" or "hoja2")
            FillSemester(sheet, tab.TabKey == "hoja1", data, header, rows);
        else
            FillMatrix(sheet, tab, header, rows);

        sheet.AddDetail("Observaciones", Text(data, "summaryNotes"));
        sheet.UpdateDimension(tab.TabKey is "primero_y_tercero" or "quinto_y_septimo" ? "S" : null);
    }

    private static void FillMatrix(CoordinatorWorksheet sheet, CoordinatorWorkbookTab tab, JsonElement header, JsonElement[] rows)
    {
        var monthNames = ResolveUpperMonths(tab);
        switch (tab.TabKey)
        {
            case "actividades":
                var bySemester = rows.ToLookup(row => int.TryParse(Text(row, "semester"), out var semester) && semester >= 5);
                sheet.Write("F", 1, "ÁNFORAS");
                sheet.Write("G", 1, "ENCUESTA SOCIOEMOCIONAL");
                sheet.FillRows(Activities, 2, 18, bySemester[false].Take(17).ToArray(), 1);
                sheet.FillRows(Activities, 30, 40, bySemester[true].Take(11).ToArray(), 29);
                sheet.FillRows(Activities, 20, 26, bySemester[false].Skip(17).ToArray(), 1);
                sheet.FillRows(Activities, 42, 53, bySemester[true].Skip(11).ToArray(), 29);
                break;
            case "asesores":
                string[] advisorCols = ["G", "H", "I", "J", "K"];
                for (var idx = 0; idx < Math.Min(advisorCols.Length, monthNames.Length); idx++)
                    sheet.Write(advisorCols[idx], 1, $"REPORTE {monthNames[idx]}");
                sheet.FillRows(Advisors, 2, 25, rows, 1);
                break;
            default:
                string[] infCols = ["H", "I", "J", "K"];
                for (var idx = 0; idx < Math.Min(infCols.Length, monthNames.Length); idx++)
                    sheet.Write(infCols[idx], 5, $"INF. {monthNames[idx]}");
                sheet.Write("S", 5, "GRUPO");
                var byShift = rows.ToLookup(row => Text(row, "shift") == "Nocturno");
                var firstShiftEnd = tab.TabKey == "primero_y_tercero" ? 22 : 16;
                var lastRow = tab.TabKey == "primero_y_tercero" ? 30 : 29;
                sheet.FillRows(Groups, 6, firstShiftEnd, byShift[false].ToArray(), 5);
                sheet.FillRows(Groups, firstShiftEnd + 2, lastRow, byShift[true].ToArray(), 5);
                sheet.Write("J", 2, $"PERÍODO: {PeriodLabel(tab, header)}");
                sheet.Write("J", 3, $"MES DE REVISIÓN: {Text(header, "reviewMonth")}");
                break;
        }

        sheet.AddDetail("Plantel", Text(header, "campus"), 2);
        sheet.AddDetail("Coordinación", Text(header, "coordinatorName"), 2);
        if (tab.TabKey is "actividades" or "asesores")
        {
            sheet.AddDetail("Periodo", PeriodLabel(tab, header), 2);
            sheet.AddDetail("Mes de revisión", Text(header, "reviewMonth"), 2);
        }
    }

    private static string[] ResolveUpperMonths(CoordinatorWorkbookTab tab)
    {
        if (tab.PrefilledData.GetValueOrDefault("meses_reporte") is not int[] numbers || numbers.Length == 0)
            return ["FEBRERO", "MARZO", "ABRIL", "MAYO", "JUNIO"];

        var culture = CultureInfo.GetCultureInfo("es-MX");
        return numbers.Select(month => month is >= 1 and <= 12
                ? culture.DateTimeFormat.GetMonthName(month).ToUpper(culture)
                : "")
            .Where(name => name.Length > 0)
            .ToArray();
    }

    private static string PeriodLabel(CoordinatorWorkbookTab tab, JsonElement header)
    {
        var label = Text(header, "periodLabel");
        return label.Length == 0 ? tab.PrefilledData.GetValueOrDefault("periodo")?.ToString() ?? "" : label;
    }

    private static void FillSemester(CoordinatorWorksheet sheet, bool programs, JsonElement data, JsonElement header, JsonElement[] rows)
    {
        var enrollment = Text(header, "currentEnrollment");
        var date = Text(header, "reportDate");
        var institutionalProgram = Text(header, "hasInstitutionalProgram");
        var totals = Field(data, "totals");
        if (programs)
        {
            sheet.Write("B", 5, Text(header, "instituteName"));
            sheet.Write("B", 7, Text(header, "coordinatorName"));
            sheet.Write("B", 9, enrollment, numeric: true);
            sheet.Write("L", 4, date);
            sheet.Write("D", 12, institutionalProgram == "SI" ? "√" : "");
            sheet.Write("F", 12, institutionalProgram == "NO" ? "√" : "");
            FillSupports(sheet, Items(data, "institutionalSupports"));
            sheet.FillRows(Programs, 18, 28, rows, 17, extendInPlace: true);
            if (totals.ValueKind == JsonValueKind.Object)
            {
                var footer = Math.Max(29, 18 + rows.Length);
                sheet.Write("A", footer, "TOTAL");
                SetTotals(sheet, totals, footer, "C D E F K L R", "tutors trained group individual definitive temporary referred");
            }
        }
        else
        {
            sheet.Write("B", 13, Text(header, "instituteName"));
            sheet.Write("C", 14, Text(header, "coordinatorName"));
            sheet.Write("C", 15, enrollment, numeric: true);
            sheet.Write("K", 14, date);
            if (institutionalProgram == "SI")
                sheet.Write("K", 13, "SI  √");
            if (institutionalProgram == "NO")
                sheet.Write("O", 13, "NO  √");
            var footer = Math.Max(33, 18 + rows.Length);
            sheet.MoveFooter(33, footer);
            sheet.FillRows(Students, 18, footer - 1, rows, 17, extendInPlace: true);
            SetTotals(sheet, totals, footer, "C D E F J", "group individual definitive temporary referred");
        }
    }

    private static void FillSupports(CoordinatorWorksheet sheet, JsonElement[] supports)
    {
        if (supports.Length == 0)
            return;

        foreach (var (support, row) in supports.Take(9).Zip(new[] { 5, 6, 7, 8, 9, 10, 11, 12, 14 }))
        {
            sheet.Write("N", row, Text(support, "name"));
            sheet.Write("Q", row, Text(support, "code"));
            var selected = Text(support, "modality");
            foreach (var (column, modality) in new[] { ("R", "Estancia Externa"), ("S", "Estancia Interna"), ("V", "Otras"), ("Y", "Ninguno") })
                sheet.Write(column, row, selected == modality ? "√" : "");
        }
        sheet.Write("N", 13, "");
        sheet.Write("Q", 13, "");
    }

    private static void SetTotals(CoordinatorWorksheet sheet, JsonElement totals, int row, string columns, string names)
    {
        foreach (var (column, name) in columns.Split(' ').Zip(names.Split(' ')))
            sheet.Write(column, row, Text(totals, name), numeric: true);
    }

    private static JsonElement Field(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var field) ? field : default;

    private static JsonElement[] Items(JsonElement value, string name) =>
        Field(value, name) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray().ToArray() : [];

    private static string Text(JsonElement value, string name) => Field(value, name) switch
    {
        { ValueKind: JsonValueKind.True } => "√",
        { ValueKind: JsonValueKind.String or JsonValueKind.Number } field => field.ToString(),
        _ => ""
    };

    private sealed class CoordinatorWorksheet(XElement root)
    {
        private static readonly HashSet<string> TextFields =
            ["tutorName", "teacherName", "subjects", "career", "programName", "studentName", "controlNumber", "groupName"];

        private readonly XElement data = root.Element(Spreadsheet + "sheetData")!;
        private readonly SortedDictionary<int, XElement> rows = new(root.Element(Spreadsheet + "sheetData")!
            .Elements(Spreadsheet + "row").ToDictionary(row => (int)row.Attribute("r")!));

        public void Write(string column, int line, string value, bool numeric = false)
        {
            var row = GetRow(line);
            var address = $"{column}{line}";
            var cell = row.Elements(Spreadsheet + "c").SingleOrDefault(item => (string?)item.Attribute("r") == address);
            if (cell?.Element(Spreadsheet + "f") is not null || (cell is null && value.Length == 0))
                return;
            if (cell is null)
            {
                cell = new XElement(Spreadsheet + "c", new XAttribute("r", address));
                var next = row.Elements(Spreadsheet + "c").FirstOrDefault(item =>
                {
                    var nextColumn = ColumnOf(item);
                    return nextColumn.Length > column.Length || (nextColumn.Length == column.Length
                        && string.CompareOrdinal(nextColumn, column) > 0);
                });
                if (next is null)
                    row.Add(cell);
                else
                    next.AddBeforeSelf(cell);
            }

            cell.RemoveNodes();
            cell.SetAttributeValue("t", null);
            if (value.Length == 0)
                return;

            if (numeric && decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                cell.Add(new XElement(Spreadsheet + "v", number.ToString(CultureInfo.InvariantCulture)));
                return;
            }

            cell.SetAttributeValue("t", "inlineStr");
            cell.Add(new XElement(Spreadsheet + "is", new XElement(Spreadsheet + "t",
                new XAttribute(XNamespace.Xml + "space", "preserve"), TecNM.Api.Modules.Compliance.ComplianceWorkbookExport.ToCellText(value))));
        }

        private void ClearRows(int columns, int from, int to)
        {
            for (var row = from; row <= to; row++)
            {
                if (!rows.ContainsKey(row))
                    continue;
                for (var col = 0; col < columns; col++)
                    Write(Column(col), row, "");
            }
        }

        public void FillRows(string[] keys, int first, int last, JsonElement[] items, int heading,
            bool extendInPlace = false)
        {
            var reserved = last - first + 1;
            var style = new XElement(GetRow(first));
            ClearRows(keys.Length, first, last);
            var nextRow = Math.Max(first, rows.Last().Key + 1);
            if (!extendInPlace && items.Length > reserved)
            {
                var headings = new XElement(GetRow(heading));
                RelocateRow(headings, nextRow++);
            }

            for (var index = 0; index < items.Length; index++)
            {
                var line = index < reserved || extendInPlace ? first + index : nextRow++;
                if (index >= reserved || !rows.ContainsKey(line))
                {
                    var styled = new XElement(style);
                    foreach (var cell in styled.Elements(Spreadsheet + "c"))
                    {
                        cell.RemoveNodes();
                        cell.SetAttributeValue("t", null);
                    }
                    RelocateRow(styled, line);
                }
                for (var col = 0; col < keys.Length; col++)
                    Write(Column(col), line, Text(items[index], keys[col]), numeric: !TextFields.Contains(keys[col]));
            }
        }

        public void MoveFooter(int oldRow, int newRow)
        {
            if (oldRow == newRow)
                return;

            var row = rows[oldRow];
            row.Remove();
            rows.Remove(oldRow);
            RelocateRow(row, newRow);
            foreach (var range in root.Descendants(Spreadsheet + "mergeCell").Where(element => (string?)element.Attribute("ref") == $"A{oldRow}:B{oldRow}"))
                range.SetAttributeValue("ref", $"A{newRow}:B{newRow}");
        }

        public void AddDetail(string label, string value, int numberOfColumns = 1)
        {
            if (value.Length == 0)
                return;
            var line = rows.Last().Key + 1;
            Write(Column(0), line, label + ":");
            Write(Column(numberOfColumns), line, value);
        }

        public void UpdateDimension(string? endColumnOverride)
        {
            var dimension = root.Element(Spreadsheet + "dimension")!;
            var parts = ((string)dimension.Attribute("ref")!).Split(':');
            var endColumn = endColumnOverride ?? string.Concat(parts[^1].TakeWhile(char.IsLetter));
            dimension.SetAttributeValue("ref", $"{parts[0]}:{endColumn}{rows.Last().Key}");
        }

        private XElement GetRow(int line)
        {
            if (rows.TryGetValue(line, out var row))
                return row;

            row = new XElement(Spreadsheet + "row");
            RelocateRow(row, line);
            return row;
        }

        private void RelocateRow(XElement row, int line)
        {
            row.SetAttributeValue("r", line);
            foreach (var cell in row.Elements(Spreadsheet + "c"))
                cell.SetAttributeValue("r", $"{ColumnOf(cell)}{line}");
            var next = rows.Last().Key < line ? null : rows.FirstOrDefault(item => item.Key > line).Value;
            if (next is null) data.Add(row);
            else next.AddBeforeSelf(row);
            rows.Add(line, row);
        }

        private static string ColumnOf(XElement cell) => string.Concat(((string)cell.Attribute("r")!).TakeWhile(char.IsLetter));

        private static string Column(int index) => index < 26 ? ((char)('A' + index)).ToString() : $"A{(char)('A' + index - 26)}";
    }
}
