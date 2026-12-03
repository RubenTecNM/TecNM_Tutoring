using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using static TecNM.Api.Modules.Compliance.OfficeTemplatePackage;

namespace TecNM.Api.Modules.Compliance;

public sealed class ComplianceWorkbookExport(IWebHostEnvironment environment, IConfiguration configuration)
{
    private const string MonthlyTemplate = "Anexos Seguimiento de Tutorías-MENSUAL-FJ-26.xlsx";
    private const string FinalTemplate = "Anexos Seguimiento de Tutorías-FINAL- FJ-26.xlsx";
    private const string DiagnosisTemplate = "DIAGNOSTICO-INICIAL TUTORIAS - FJ-26.xlsx";
    private static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";

    public async Task<byte[]?> ExportAsync(DeliverableFormTask task, bool preview,
        string? tabKey, CancellationToken cancellationToken)
    {
        var template = task.FormatKey switch
        {
            "DiagnosticoInicial" => DiagnosisTemplate,
            "SeguimientoFinal" => FinalTemplate,
            _ => MonthlyTemplate
        };
        using var output = await OpenAsync(environment, configuration, template, cancellationToken);
        if (output is null)
            return null;

        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            if (task.FormatKey == "DiagnosticoInicial")
            {
                const string path = "xl/worksheets/sheet1.xml";
                var sheet = ReadXml(archive, path);
                FillDiagnosis(sheet.Root!.Element(Spreadsheet + "sheetData")!, task.FormPayload);
                WriteXml(archive, path, sheet);
            }
            else
            {
                var isFinal = task.FormatKey == "SeguimientoFinal";
                var tabs = isFinal ? FollowUpWorkbook.FinalTabs : FollowUpWorkbook.MonthlyTabs;
                var saved = ReadObject(task.FormPayload, "tabs");
                for (var index = 0; index < tabs.Count; index++)
                {
                    var sheet = ReadObject(saved, tabs[index].TabKey);
                    if (sheet.ValueKind != JsonValueKind.Object)
                        continue;

                    var path = $"xl/worksheets/sheet{index + 1}.xml";
                    var templateSheet = ReadXml(archive, path);
                    var cells = templateSheet.Root!.Element(Spreadsheet + "sheetData")!;
                    if (isFinal)
                        FillFinalSheet(cells, index, sheet);
                    else
                        FillMonthlySheet(cells, index, sheet, task);
                    WriteXml(archive, path, templateSheet);
                }

                if (!preview)
                {
                    if (tabKey is not null)
                        RetainSingleSheet(archive, tabs, tabKey);
                    else
                        AddCaptureSheet(archive, task, saved, tabs);
                }
                else if (tabKey is not null)
                    SelectSheet(archive, tabs, tabKey);
            }
        }
        return output.ToArray();
    }

    private static void RetainSingleSheet(ZipArchive archive, IReadOnlyList<DeliverableTab> tabs, string tabKey)
    {
        const string workbookPath = "xl/workbook.xml";
        const string relsPath = "xl/_rels/workbook.xml.rels";
        const string contentTypesPath = "[Content_Types].xml";
        const string stringsPath = "xl/sharedStrings.xml";

        var workbook = ReadXml(archive, workbookPath);
        var relationships = ReadXml(archive, relsPath);
        var contentTypes = ReadXml(archive, contentTypesPath);
        var sheets = workbook.Root!.Element(Spreadsheet + "sheets")!.Elements().ToArray();
        XDocument? retained = null;

        for (var index = 0; index < sheets.Length; index++)
        {
            var sheet = sheets[index];
            var relId = (string)sheet.Attribute(OfficeRelationships + "id")!;
            var relationship = relationships.Root!.Elements().Single(item => (string?)item.Attribute("Id") == relId);
            var target = (string)relationship.Attribute("Target")!;
            var path = target.StartsWith('/') ? target[1..] : $"xl/{target}";

            if (index < tabs.Count && tabs[index].TabKey == tabKey)
            {
                sheet.SetAttributeValue("state", null);
                var ws = ReadXml(archive, path);
                var sheetView = ws.Root!.Element(Spreadsheet + "sheetViews")?.Element(Spreadsheet + "sheetView");
                sheetView?.SetAttributeValue("tabSelected", "1");
                retained = ws;
                WriteXml(archive, path, ws);
                continue;
            }

            sheet.Remove();
            relationship.Remove();
            archive.GetEntry(path)?.Delete();
            archive.GetEntry($"xl/worksheets/_rels/{Path.GetFileName(path)}.rels")?.Delete();
            contentTypes.Root!.Elements()
                .FirstOrDefault(item => (string?)item.Attribute("PartName") == $"/{path}")?.Remove();
        }

        var wbView = workbook.Root.Element(Spreadsheet + "bookViews")?.Element(Spreadsheet + "workbookView");
        wbView?.SetAttributeValue("activeTab", 0);
        wbView?.SetAttributeValue("firstSheet", 0);

        if (retained is not null && archive.GetEntry(stringsPath) is not null)
        {
            var strings = ReadXml(archive, stringsPath);
            var used = retained.Descendants(Spreadsheet + "c")
                .Where(cell => (string?)cell.Attribute("t") == "s")
                .Select(cell => (int?)cell.Element(Spreadsheet + "v")).OfType<int>().ToHashSet();
            foreach (var (element, idx) in strings.Root!.Elements(Spreadsheet + "si").Select((item, idx) => (item, idx)))
                if (!used.Contains(idx))
                    element.ReplaceNodes(new XElement(Spreadsheet + "t", ""));
            WriteXml(archive, stringsPath, strings);
        }

        WriteXml(archive, workbookPath, workbook);
        WriteXml(archive, relsPath, relationships);
        WriteXml(archive, contentTypesPath, contentTypes);
    }

    private static void SelectSheet(ZipArchive archive, IReadOnlyList<DeliverableTab> tabs, string tabKey)
    {
        const string path = "xl/workbook.xml";
        var workbook = ReadXml(archive, path);
        var root = workbook.Root!;
        var sheets = root.Element(Spreadsheet + "sheets")!.Elements().ToArray();
        for (var index = 0; index < sheets.Length; index++)
        {
            var selected = tabs[index].TabKey == tabKey;
            sheets[index].SetAttributeValue("state", selected ? null : "hidden");
            if (!selected)
                continue;

            var view = root.Element(Spreadsheet + "bookViews")?.Element(Spreadsheet + "workbookView");
            view?.SetAttributeValue("activeTab", index);
            view?.SetAttributeValue("firstSheet", index);
        }
        WriteXml(archive, path, workbook);
    }

    private static void FillDiagnosis(XElement cells, JsonElement form)
    {
        SetCell(cells, "D5", $"Fecha: {Text(form, "reportDate")}");
        SetCell(cells, "B6", $"Tutor: {Text(form, "tutorName")}");
        SetCell(cells, "D6", $"Grupo: {Text(form, "groupName")}");
        SetCell(cells, "D7", $"Turno: {Text(form, "shift")}");
        SetCell(cells, "D8", $"Periodo: {Text(form, "periodLabel")}");
        SetCell(cells, "B11", Text(form, "totalReceivedStudents"), numeric: true);
        SetCell(cells, "B15", Text(form, "droppedOutCount"), numeric: true);
        SetCell(cells, "B17", Text(form, "dropoutReasons"));
        SetCell(cells, "B20", $"Aprobados: {Text(form, "approvedCount")}");
        SetCell(cells, "B21", $"Reprobados: {Text(form, "failedCount")}");
        SetCell(cells, "B23", Text(form, "groupCharacteristics"));
    }

    private static void FillFinalSheet(XElement cells, int sheetIndex, JsonElement sheet)
    {
        var header = ReadObject(sheet, "header");
        var tutor = Text(header, "tutorName");
        var date = Text(header, "reportDate");
        var group = Text(header, "groupName");
        var shift = Text(header, "shift");

        switch (sheetIndex)
        {
            case 0:
                var signature = ReadObject(sheet, "signature");
                SetCell(cells, "A5", $"Nombre del Tutor: {tutor}");
                SetCell(cells, "F5", $"Fecha: {date}");
                SetCell(cells, "B6", Text(header, "educationalProgram"));
                SetCell(cells, "C6", $"Grupo: {group}    Turno: {shift}");
                SetCell(cells, "F6", $"Hora: {Text(header, "scheduleHour")}");
                SetCell(cells, "A46", Text(sheet, "observations"));
                SetCell(cells, "C55", Text(signature, "deliveryDate"));
                SetCell(cells, "A59", Text(signature, "coordinatorName"));
                SetCell(cells, "D59", Text(signature, "departmentHeadName"));
                SetCell(cells, "B63", tutor);
                FillRoster(cells, ArrayItems(sheet, "rows"), 26);
                break;
            case 1:
                SetCell(cells, "D3", $"Fecha: {date}");
                SetCell(cells, "B4", $"Tutor: {tutor}");
                SetCell(cells, "D4", $"Grupo: {group}");
                SetCell(cells, "D5", $"Turno: {shift}");
                SetCell(cells, "B8", Text(sheet, "activitiesPerformed"));
                SetCell(cells, "B14", $"Desertores: {Text(sheet, "droppedOutCount")}");
                SetCell(cells, "B15", Text(sheet, "dropoutReasons"));
                SetCell(cells, "B17", $"Total: {Text(sheet, "totalStudents")}");
                SetCell(cells, "B18", $"Aprobados: {Text(sheet, "approvedCount")}    Reprobados: {Text(sheet, "failedCount")}");
                SetCell(cells, "B43", Text(sheet, "goalsMetSummary"));
                SetCell(cells, "B46", Text(sheet, "tutorialFeedback"));
                FillRows(ArrayItems(sheet, "failureCausesBySubject"), 23, 19, (row, line) =>
                {
                    SetCell(cells, $"B{line}", Text(row, "subjectName"));
                    SetCell(cells, $"C{line}", Text(row, "teacherName"));
                    SetCell(cells, $"D{line}", Text(row, "students"), numeric: true);
                    SetCell(cells, $"E{line}", Text(row, "failureCause"));
                });
                break;
            case 2:
                SetCell(cells, "B3", $"Carrera: {Text(header, "educationalProgram")}");
                SetCell(cells, "B5", $"Nombre del Tutor: {tutor}");
                SetCell(cells, "K3", $"Fecha: {date}");
                SetCell(cells, "G5", $"Semestre: {Text(header, "semester")}");
                SetCell(cells, "K5", $"Turno: {shift}");
                SetCell(cells, "B18", $"Comentarios: {Text(sheet, "comments")}");
                int[] lines = [8, 9, 11, 13, 15];
                var results = ArrayItems(sheet, "rows");
                for (var row = 0; row < Math.Min(results.Length, lines.Length); row++)
                {
                    var line = lines[row];
                    SetCell(cells, $"B{line}", Text(results[row], "subjectName"));
                    SetCell(cells, $"D{line}", Text(results[row], "teacherName"));
                    var units = ArrayItems(results[row], "units");
                    for (var unit = 0; unit < units.Length; unit++)
                        SetCell(cells, $"{(char)('E' + unit)}{line}", units[unit].GetString(), numeric: true);
                    SetCell(cells, $"M{line}", Text(results[row], "averageFailurePercent"), numeric: true);
                }
                break;
            case 3:
                SetCell(cells, "B4", $"Fecha: {date}");
                SetCell(cells, "B5", $"Tutor: {tutor}");
                SetCell(cells, "B7", Text(sheet, "groupDescription"));
                SetCell(cells, "B9", $"Fortalezas: {Text(sheet, "strengths")}");
                SetCell(cells, "B11", $"Áreas de oportunidad: {Text(sheet, "opportunityAreas")}");
                SetCell(cells, "B13", $"Recomendaciones: {Text(sheet, "recommendations")}");
                break;
        }
    }

    private static JsonElement[] ArrayItems(JsonElement item, string key) =>
        ReadObject(item, key) is { ValueKind: JsonValueKind.Array } rows ? rows.EnumerateArray().ToArray() : [];

    private static void FillRoster(XElement cells, JsonElement[] items, int capacity) =>
        FillRows(items, 9, capacity, (row, line) =>
        {
            SetCell(cells, $"B{line}", Text(row, "studentName"));
            SetCell(cells, $"C{line}", Text(row, "groupCount"), numeric: true);
            SetCell(cells, $"D{line}", Text(row, "individualCount"), numeric: true);
            SetCell(cells, $"E{line}", Text(row, "referredCount"), numeric: true);
            SetCell(cells, $"F{line}", Text(row, "referredArea"));
        });

    private static void FillMonthlySheet(XElement cells, int sheetIndex, JsonElement sheet, DeliverableFormTask task)
    {
        var header = ReadObject(sheet, "header");
        var tutor = Text(header, "tutorName");
        var month = CultureInfo.GetCultureInfo("es-MX").DateTimeFormat.GetMonthName(task.ReportingMonth);
        var rows = ReadObject(sheet, "rows");
        if (rows.ValueKind != JsonValueKind.Array)
            return;

        var items = rows.EnumerateArray().ToArray();
        switch (sheetIndex)
        {
            case 0:
                SetCell(cells, "C9", month);
                SetCell(cells, "C10", tutor);
                SetCell(cells, "C11", Text(header, "groupName"));
                SetCell(cells, "C6", Text(header, "career"));
                FillRows(items, 13, 50, (row, line) =>
                {
                    SetCell(cells, $"B{line}", Text(row, "matricula"));
                    SetCell(cells, $"C{line}", Text(row, "studentName"));
                    var codes = ReadObject(row, "incidences");
                    var notes = Text(row, "notes");
                    if (codes.ValueKind == JsonValueKind.Array && codes.GetArrayLength() > 0)
                        notes = $"Incidencias: {string.Join(", ", codes.EnumerateArray())}. {notes}";
                    SetCell(cells, $"BA{line}", notes);
                });
                break;
            case 1:
                FillRows(items, 7, 12, (row, line) =>
                {
                    SetCell(cells, $"A{line}", Text(row, "subjectName"));
                    var topics = ReadObject(row, "topics").EnumerateArray().ToArray();
                    for (var index = 0; index < topics.Length; index++)
                        SetCell(cells, $"{(char)('B' + index)}{line}", topics[index].GetString(), numeric: true);
                    SetCell(cells, $"J{line}", Text(row, "observations"));
                });
                break;
            case 2:
                SetCell(cells, "B3", $"Carrera: {Text(header, "career")}");
                SetCell(cells, "B5", $"Nombre del Tutor: {tutor}");
                SetCell(cells, "K5", $"Turno: {Text(header, "shift")}");
                for (var index = 0; index < Math.Min(items.Length, 7); index++)
                {
                    var line = 8 + 2 * index;
                    var row = items[index];
                    SetCell(cells, $"B{line}", Text(row, "subjectName"));
                    if (FollowUpWorkbook.TryCount(row, "enrolled", out var enrolled) && enrolled > 0
                        && FollowUpWorkbook.TryCount(row, "failed", out var failed))
                        SetCell(cells, $"M{line}", $"{100m * failed / enrolled:0.##}%");
                }
                break;
            case 3:
                SetCell(cells, "A5", $"Nombre del Tutor: {tutor}");
                SetCell(cells, "A6", $"Programa educativo: {Text(header, "career")}");
                SetCell(cells, "C6", $"Grupo: {Text(header, "groupName")}");
                SetCell(cells, "A41", $"Observaciones: {Text(sheet, "observations")}");
                FillRoster(cells, items, 25);
                break;
            case 4:
                SetCell(cells, "C7", tutor);
                SetCell(cells, "C8", Text(header, "periodLabel"));
                SetCell(cells, "C9", Text(header, "shift"));
                SetCell(cells, "G8", Text(header, "groupName"));
                SetCell(cells, "G9", Text(header, "career"));
                if (items.FirstOrDefault().ValueKind == JsonValueKind.Object)
                {
                    var row = items[0];
                    SetCell(cells, "G7", Text(row, "sessionDate"));
                    SetCell(cells, "D11", Text(row, "studentName"));
                    SetCell(cells, "D12", Text(row, "matricula"));
                    SetCell(cells, "B15", Text(row, "reason"));
                    SetCell(cells, "B21", Text(row, "agreements"));
                    if (ReadObject(row, "referred").ValueKind == JsonValueKind.True)
                        SetCell(cells, "C26", "Sí");
                }
                break;
            case 5:
                SetCell(cells, "A3", $"TUTORÍA GRUPAL    GRUPO: {Text(header, "groupName")}");
                SetCell(cells, "A4", $"PERIODO: {Text(header, "periodLabel")}");
                SetCell(cells, "A5", $"DOCENTE: {tutor}");
                SetCell(cells, "C7", $"ASISTENCIA DEL MES DE: {month}");
                FillRows(items, 9, 30, (row, line) =>
                {
                    SetCell(cells, $"B{line}", Text(row, "studentName"));
                    for (var session = 1; session <= 4; session++)
                    {
                        var value = ReadObject(row, $"s{session}");
                        SetCell(cells, $"{(char)('B' + session)}{line}",
                            value.ValueKind == JsonValueKind.True ? "1" : "0", numeric: true);
                    }
                });
                break;
        }
    }

    private static void FillRows(JsonElement[] rows, int first, int capacity, Action<JsonElement, int> fill)
    {
        for (var index = 0; index < Math.Min(rows.Length, capacity); index++)
            fill(rows[index], first + index);
    }

    private static void AddCaptureSheet(ZipArchive archive, DeliverableFormTask task, JsonElement saved,
        IReadOnlyList<DeliverableTab> tabs)
    {
        const string path = "xl/worksheets/seguimiento-capturas.xml";
        const string relationshipId = "rIdTutoringCapture";
        var workbook = ReadXml(archive, "xl/workbook.xml");
        var sheets = workbook.Root!.Element(Spreadsheet + "sheets")!;
        var sheetId = sheets.Elements().Max(sheet => (int)sheet.Attribute("sheetId")!) + 1;
        sheets.Add(new XElement(Spreadsheet + "sheet", new XAttribute("name", "Capturas"),
            new XAttribute("sheetId", sheetId), new XAttribute(OfficeRelationships + "id", relationshipId)));
        workbook.Root.Element(Spreadsheet + "calcPr")?.SetAttributeValue("fullCalcOnLoad", "1");
        WriteXml(archive, "xl/workbook.xml", workbook);

        var relationships = ReadXml(archive, "xl/_rels/workbook.xml.rels");
        relationships.Root!.Add(new XElement(PackageRelationships + "Relationship", new XAttribute("Id", relationshipId),
            new XAttribute("Type", OfficeRelationships.NamespaceName + "/worksheet"),
            new XAttribute("Target", "worksheets/seguimiento-capturas.xml")));
        WriteXml(archive, "xl/_rels/workbook.xml.rels", relationships);

        var content = ReadXml(archive, "[Content_Types].xml");
        content.Root!.Add(new XElement(ContentTypes + "Override", new XAttribute("PartName", "/" + path),
            new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
        WriteXml(archive, "[Content_Types].xml", content);

        var cells = new XElement(Spreadsheet + "sheetData");
        var columns = new XElement(Spreadsheet + "cols",
            new XElement(Spreadsheet + "col", new XAttribute("min", 1), new XAttribute("max", 1),
                new XAttribute("width", 35), new XAttribute("customWidth", 1)),
            new XElement(Spreadsheet + "col", new XAttribute("min", 2), new XAttribute("max", 3),
                new XAttribute("width", 45), new XAttribute("customWidth", 1)));
        var document = new XDocument(new XElement(Spreadsheet + "worksheet", columns, cells));
        AddCaptureRow(cells, "Hoja", "Campo", "Valor");
        AddCaptureRow(cells, task.Title, "Docente", task.DocenteClave);
        AddCaptureRow(cells, task.Title, "Periodo / mes", $"{task.PeriodoId} / {task.ReportingMonth}");
        foreach (var tab in tabs)
            AddFields(cells, tab.Label, "", ReadObject(saved, tab.TabKey));
        WriteXml(archive, path, document);
    }

    private static void AddFields(XElement cells, string title, string key, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var field in value.EnumerateObject())
                {
                    if (field.Name != "dataUrl")
                        AddFields(cells, title, key.Length == 0 ? field.Name : $"{key}.{field.Name}", field.Value);
                }
                break;
            case JsonValueKind.Array:
                var index = 1;
                foreach (var item in value.EnumerateArray())
                    AddFields(cells, title, $"{key}[{index++}]", item);
                break;
            case JsonValueKind.Undefined:
            case JsonValueKind.Null:
                break;
            default:
                var text = value.ToString();
                if (text.Length > 0)
                    AddCaptureRow(cells, title, key, text);
                break;
        }
    }

    private static void AddCaptureRow(XElement cells, string category, string label, string value)
    {
        const int chunkSize = 16000;
        for (var offset = 0; offset < value.Length;)
        {
            var length = Math.Min(chunkSize, value.Length - offset);
            if (offset + length < value.Length && char.IsHighSurrogate(value[offset + length - 1]))
                length--;
            var line = (int?)(cells.LastNode as XElement)?.Attribute("r") + 1 ?? 1;
            var row = new XElement(Spreadsheet + "row", new XAttribute("r", line));
            row.Add(CreateTextCell($"A{line}", category), CreateTextCell($"B{line}", label),
                CreateTextCell($"C{line}", value.Substring(offset, length)));
            cells.Add(row);
            offset += length;
        }
    }

    private static void SetCell(XElement cells, string address, string? value, bool numeric = false)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        var column = address.TakeWhile(char.IsLetter).Count();
        var row = cells.Elements(Spreadsheet + "row").Single(item =>
            (string?)item.Attribute("r") == address[column..]);
        var target = row.Elements(Spreadsheet + "c").SingleOrDefault(cell => (string?)cell.Attribute("r") == address);
        if (target?.Element(Spreadsheet + "f") is not null)
            return;

        var replacement = numeric && decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? new XElement(Spreadsheet + "c", new XAttribute("r", address),
                new XElement(Spreadsheet + "v", number.ToString(CultureInfo.InvariantCulture)))
            : CreateTextCell(address, value);

        if (target is not null)
        {
            replacement.SetAttributeValue("s", (string?)target.Attribute("s"));
            target.ReplaceWith(replacement);
            return;
        }

        var next = row.Elements(Spreadsheet + "c").FirstOrDefault(cell =>
        {
            var reference = cell.Attribute("r")!.Value;
            var letters = reference.TakeWhile(char.IsLetter).Count();
            return letters > column || (letters == column && string.CompareOrdinal(reference, address) > 0);
        });
        if (next is null)
            row.Add(replacement);
        else
            next.AddBeforeSelf(replacement);
    }

    private static XElement CreateTextCell(string address, string value) =>
        new(Spreadsheet + "c", new XAttribute("r", address), new XAttribute("t", "inlineStr"),
            new XElement(Spreadsheet + "is", new XElement(Spreadsheet + "t",
                new XAttribute(XNamespace.Xml + "space", "preserve"),
                ToCellText(value))));

    internal static string ToCellText(string value)
    {
        const int maxLength = 32767;
        var text = new StringBuilder(Math.Min(value.Length + 1, maxLength));
        if (StartsWithFormulaTrigger(value))
            text.Append('\'');

        foreach (var rune in value.EnumerateRunes())
        {
            if (text.Length + rune.Utf16SequenceLength > maxLength)
                break;
            if (!rune.IsBmp || XmlConvert.IsXmlChar((char)rune.Value))
                text.Append(rune.ToString());
        }
        return text.ToString();
    }

    private static bool StartsWithFormulaTrigger(string value)
    {
        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch) && ch is not ('\t' or '\r'))
                continue;
            return ch is '=' or '+' or '-' or '@' or '\t' or '\r';
        }
        return false;
    }

    private static JsonElement ReadObject(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var field) ? field : default;

    private static string Text(JsonElement item, string key) => ReadObject(item, key).ToString();
}
