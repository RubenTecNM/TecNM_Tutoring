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
                var isIndividualMultiFicha = !preview && !isFinal
                    && string.Equals(tabKey, "seguimiento_individual", StringComparison.OrdinalIgnoreCase);
                for (var index = 0; index < tabs.Count; index++)
                {
                    if (isIndividualMultiFicha)
                        break;
                    var sheet = ReadObject(saved, tabs[index].TabKey);
                    if (sheet.ValueKind != JsonValueKind.Object)
                        continue;

                    var path = $"xl/worksheets/sheet{index + 1}.xml";
                    var templateSheet = ReadXml(archive, path);
                    var cells = templateSheet.Root!.Element(Spreadsheet + "sheetData")!;
                    if (isFinal)
                        FillFinalSheet(cells, index, sheet);
                    else
                        FillMonthlySheet(templateSheet.Root!, cells, index, sheet, task);
                    WriteXml(archive, path, templateSheet);
                }

                if (!preview)
                {
                    if (tabKey is not null)
                    {
                        if (!isFinal && string.Equals(tabKey, "seguimiento_individual", StringComparison.OrdinalIgnoreCase))
                            BuildIndividualSessionSheets(archive, ReadObject(saved, tabKey), task);
                        else
                            RetainSingleSheet(archive, tabs, tabKey);
                    }
                    else if (isFinal)
                        AddCaptureSheet(archive, task, saved, tabs);
                    else
                        EnsureWorkbookStartsOnFirstSheet(archive);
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

    private static void EnsureWorkbookStartsOnFirstSheet(ZipArchive archive)
    {
        const string wbPath = "xl/workbook.xml";
        var wb = ReadXml(archive, wbPath);
        var wbView = wb.Root!.Element(Spreadsheet + "bookViews")?.Element(Spreadsheet + "workbookView");
        wbView?.SetAttributeValue("activeTab", 0);
        wbView?.SetAttributeValue("firstSheet", 0);
        wb.Root.Element(Spreadsheet + "calcPr")?.SetAttributeValue("fullCalcOnLoad", "1");
        WriteXml(archive, wbPath, wb);
    }

    private static void FillMonthlySheet(XElement worksheetRoot, XElement cells, int sheetIndex, JsonElement sheet, DeliverableFormTask task)
    {
        var header = ReadObject(sheet, "header");
        var tutor = Text(header, "tutorName");
        if (string.IsNullOrWhiteSpace(tutor))
            tutor = task.PrefilledData.GetValueOrDefault("docente_nombre", "");
        var rawMonth = CultureInfo.GetCultureInfo("es-MX").DateTimeFormat.GetMonthName(task.ReportingMonth);
        var month = rawMonth.Length > 0 ? char.ToUpper(rawMonth[0], CultureInfo.GetCultureInfo("es-MX")) + rawMonth[1..] : "";
        var rows = ReadObject(sheet, "rows");
        if (rows.ValueKind != JsonValueKind.Array)
            return;

        var items = rows.EnumerateArray().ToArray();
        switch (sheetIndex)
        {
            case 0:
                SetCell(cells, "C6", !string.IsNullOrWhiteSpace(Text(header, "career")) ? Text(header, "career") : task.PrefilledData.GetValueOrDefault("carrera", ""));
                SetCell(cells, "C7", task.PrefilledData.GetValueOrDefault("semestre", ""));
                SetCell(cells, "C9", month);
                SetCell(cells, "C10", tutor);
                SetCell(cells, "C11", !string.IsNullOrWhiteSpace(Text(header, "groupName")) ? Text(header, "groupName") : task.PrefilledData.GetValueOrDefault("grupo", ""));
                FillRows(items, 13, Math.Max(items.Length, 50), (row, line) =>
                {
                    SetCell(cells, $"A{line}", (line - 12).ToString(CultureInfo.InvariantCulture), numeric: true);
                    SetCell(cells, $"B{line}", Text(row, "matricula"));
                    SetCell(cells, $"C{line}", Text(row, "studentName"));
                    var codes = ReadObject(row, "incidences");
                    var notes = Text(row, "notes");
                    if (codes.ValueKind == JsonValueKind.Array && codes.GetArrayLength() > 0)
                        notes = $"Incidencias: {string.Join(", ", codes.EnumerateArray())}. {notes}".Trim();
                    SetCell(cells, $"BA{line}", notes);
                });
                break;
            case 1:
                FillRows(items, 7, Math.Max(items.Length, 12), (row, line) =>
                {
                    SetCell(cells, $"A{line}", Text(row, "subjectName"));
                    var topics = ReadObject(row, "topics").EnumerateArray().ToArray();
                    for (var index = 0; index < Math.Min(topics.Length, 8); index++)
                        SetCell(cells, $"{(char)('B' + index)}{line}", topics[index].GetString(), numeric: true);
                    SetCell(cells, $"J{line}", Text(row, "observations"));
                });
                break;
            case 2:
                SetCell(cells, "B3", $"Carrera: {Text(header, "career")}");
                SetCell(cells, "B5", $"Nombre del Tutor: {tutor}");
                SetCell(cells, "K5", $"Turno: {Text(header, "shift")}");
                for (var index = 0; index < items.Length; index++)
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
                var obsRow = Math.Max(41, 10 + items.Length);
                SetCell(cells, $"A{obsRow}", $"Observaciones: {Text(sheet, "observations")}");
                FillRoster(cells, items, Math.Max(items.Length, 25));
                break;
            case 4:
                FillIndividualFicha(cells, items.FirstOrDefault(), header, tutor, task);
                if (items.Length > 1)
                {
                    SetCell(cells, "B40", "SESIONES INDIVIDUALES ADICIONALES");
                    for (var idx = 1; idx < items.Length; idx++)
                    {
                        var r = items[idx];
                        var line = 40 + idx;
                        SetCell(cells, $"B{line}", $"{FormatSessionDateEs(Text(r, "sessionDate"))} · {Text(r, "matricula")} · {Text(r, "studentName")} | Problemática: {Text(r, "reason")} | Atención: {Text(r, "attention")} | Seguimiento: {Text(r, "agreements")}");
                    }
                }
                break;
            case 5:
                FillDynamicAttendanceSheet(worksheetRoot, sheet, items, header, tutor, month);
                break;
        }
    }

    private static void FillIndividualFicha(
        XElement cells, JsonElement row, JsonElement header, string tutor, DeliverableFormTask task)
    {
        var periodLabel = !string.IsNullOrWhiteSpace(Text(header, "periodLabel"))
            ? Text(header, "periodLabel")
            : task.PrefilledData.GetValueOrDefault("periodo", "");
        var shift = !string.IsNullOrWhiteSpace(Text(header, "shift"))
            ? Text(header, "shift")
            : task.PrefilledData.GetValueOrDefault("turno", "");
        var groupName = !string.IsNullOrWhiteSpace(Text(header, "groupName"))
            ? Text(header, "groupName")
            : task.PrefilledData.GetValueOrDefault("grupo", "");
        var career = !string.IsNullOrWhiteSpace(Text(header, "career"))
            ? Text(header, "career")
            : task.PrefilledData.GetValueOrDefault("carrera", "");

        SetCell(cells, "C7", tutor);
        SetCell(cells, "C8", periodLabel);
        SetCell(cells, "C9", shift);
        SetCell(cells, "G8", groupName);
        SetCell(cells, "G9", career);

        if (row.ValueKind != JsonValueKind.Object)
            return;

        SetCell(cells, "G7", FormatSessionDateEs(Text(row, "sessionDate")));
        SetCell(cells, "D11", Text(row, "studentName"));
        SetCell(cells, "D12", Text(row, "matricula"));
        SetCell(cells, "B15", Text(row, "reason"));
        var attention = Text(row, "attention");
        SetCell(cells, "B21", !string.IsNullOrWhiteSpace(attention) ? attention : Text(row, "agreements"));

        var referred = ReadObject(row, "referred").ValueKind == JsonValueKind.True;
        SetCell(cells, "C26", referred ? "SI ___X___" : "SI _________");
        SetCell(cells, "E26", referred ? "NO _________" : "NO ___X___");
        SetCell(cells, "B28", referred ? Text(row, "referredArea") : "");
        SetCell(cells, "B33", Text(row, "agreements"));

        var outcome = Text(row, "outcome");
        SetCell(cells, "B38", outcome == "favorable" ? "RESULTADO FAVORABLE:   [ X ]" : "RESULTADO FAVORABLE:");
        SetCell(cells, "E38", outcome == "unfavorable" ? "NO FAVORABLE:   [ X ]" : "NO FAVORABLE:");
    }

    private static void BuildIndividualSessionSheets(ZipArchive archive, JsonElement sheet, DeliverableFormTask task)
    {
        const string templateSheetPath = "xl/worksheets/sheet5.xml";
        const string workbookPath = "xl/workbook.xml";
        const string relsPath = "xl/_rels/workbook.xml.rels";
        const string contentTypesPath = "[Content_Types].xml";

        var baseTemplate = ReadXml(archive, templateSheetPath);
        var header = ReadObject(sheet, "header");
        var tutor = Text(header, "tutorName");
        if (string.IsNullOrWhiteSpace(tutor))
            tutor = task.PrefilledData.GetValueOrDefault("docente_nombre", "");

        var rowsProp = ReadObject(sheet, "rows");
        var items = rowsProp.ValueKind == JsonValueKind.Array
            ? rowsProp.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Object).ToArray()
            : [];
        if (items.Length == 0)
            items = [default];

        var workbook = ReadXml(archive, workbookPath);
        var relationships = ReadXml(archive, relsPath);
        var contentTypes = ReadXml(archive, contentTypesPath);

        // Elimina todas las hojas originales del libro mensual para dejar únicamente las fichas individuales
        var sheetsEl = workbook.Root!.Element(Spreadsheet + "sheets")!;
        foreach (var existingSheet in sheetsEl.Elements().ToArray())
        {
            var relId = (string)existingSheet.Attribute(OfficeRelationships + "id")!;
            var rel = relationships.Root!.Elements().FirstOrDefault(item => (string?)item.Attribute("Id") == relId);
            if (rel is not null)
            {
                var target = (string)rel.Attribute("Target")!;
                var partPath = target.StartsWith('/') ? target[1..] : $"xl/{target}";
                archive.GetEntry(partPath)?.Delete();
                archive.GetEntry($"xl/worksheets/_rels/{Path.GetFileName(partPath)}.rels")?.Delete();
                contentTypes.Root!.Elements()
                    .FirstOrDefault(item => (string?)item.Attribute("PartName") == $"/{partPath}")?.Remove();
                rel.Remove();
            }
            existingSheet.Remove();
        }

        // Quita definedNames ligados a hojas eliminadas
        workbook.Root.Element(Spreadsheet + "definedNames")?.Remove();

        var usedTabNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < items.Length; i++)
        {
            var row = items[i];
            var sheetCopy = new XDocument(baseTemplate);
            var wsRoot = sheetCopy.Root!;
            var sheetData = wsRoot.Element(Spreadsheet + "sheetData")!;
            FillIndividualFicha(sheetData, row, header, tutor, task);

            var sheetView = wsRoot.Element(Spreadsheet + "sheetViews")?.Element(Spreadsheet + "sheetView");
            sheetView?.SetAttributeValue("tabSelected", i == 0 ? "1" : "0");

            var sheetFileName = $"sheet{i + 1}.xml";
            var sheetPartPath = $"xl/worksheets/{sheetFileName}";
            var relId = $"rIdInd{i + 1}";
            var tabName = BuildUniqueExcelSheetName(row, i + 1, usedTabNames);

            WriteXml(archive, sheetPartPath, sheetCopy);
            sheetsEl.Add(new XElement(Spreadsheet + "sheet",
                new XAttribute("name", tabName),
                new XAttribute("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture)),
                new XAttribute(OfficeRelationships + "id", relId)));
            relationships.Root!.Add(new XElement(PackageRelationships + "Relationship",
                new XAttribute("Id", relId),
                new XAttribute("Type", OfficeRelationships.NamespaceName + "/worksheet"),
                new XAttribute("Target", $"worksheets/{sheetFileName}")));
            contentTypes.Root!.Add(new XElement(ContentTypes + "Override",
                new XAttribute("PartName", $"/{sheetPartPath}"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
        }

        var wbView = workbook.Root.Element(Spreadsheet + "bookViews")?.Element(Spreadsheet + "workbookView");
        wbView?.SetAttributeValue("activeTab", 0);
        wbView?.SetAttributeValue("firstSheet", 0);
        workbook.Root.Element(Spreadsheet + "calcPr")?.SetAttributeValue("fullCalcOnLoad", "1");

        WriteXml(archive, workbookPath, workbook);
        WriteXml(archive, relsPath, relationships);
        WriteXml(archive, contentTypesPath, contentTypes);
    }

    private static string BuildUniqueExcelSheetName(JsonElement row, int index, HashSet<string> used)
    {
        var date = row.ValueKind == JsonValueKind.Object ? FormatSessionDateEs(Text(row, "sessionDate")).Replace("/", "-") : "";
        var student = row.ValueKind == JsonValueKind.Object ? Text(row, "studentName") : "";
        if (string.IsNullOrWhiteSpace(student) && row.ValueKind == JsonValueKind.Object)
            student = Text(row, "matricula");

        var raw = !string.IsNullOrWhiteSpace(date) && !string.IsNullOrWhiteSpace(student)
            ? $"{date} {student}"
            : !string.IsNullOrWhiteSpace(student)
                ? student
                : !string.IsNullOrWhiteSpace(date)
                    ? $"Sesion {date}"
                    : $"Ficha {index}";

        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
        {
            if (ch is '\\' or '/' or '?' or '*' or '[' or ']' or ':') continue;
            sb.Append(ch);
        }
        var clean = sb.ToString().Trim();
        if (string.IsNullOrWhiteSpace(clean)) clean = $"Ficha {index}";
        if (clean.Length > 31) clean = clean[..31].Trim();

        var candidate = clean;
        var suffix = 2;
        while (!used.Add(candidate))
        {
            var tag = $" ({suffix++})";
            var maxBase = Math.Max(1, 31 - tag.Length);
            candidate = (clean.Length > maxBase ? clean[..maxBase].Trim() : clean) + tag;
        }
        return candidate;
    }

    private static void FillDynamicAttendanceSheet(
        XElement worksheetRoot, JsonElement sheet, JsonElement[] items, JsonElement header, string tutor, string month)
    {
        var sessionDates = ReadObject(sheet, "sessions") is { ValueKind: JsonValueKind.Array } sessArr && sessArr.GetArrayLength() > 0
            ? sessArr.EnumerateArray().Select(s => Text(s, "date")).ToArray()
            : ["", "", "", ""];

        var sessionCount = sessionDates.Length;
        var pctColIdx = 3 + sessionCount; // 1-based: Col 1=No, Col 2=Nombre, Cols 3..2+S=Sesiones, Col 3+S=% Asistencia
        var lastSessCol = ExcelCol(2 + sessionCount);
        var pctCol = ExcelCol(pctColIdx);

        var sheetData = new XElement(Spreadsheet + "sheetData");
        var merges = new XElement(Spreadsheet + "mergeCells");
        void Merge(string range) => merges.Add(new XElement(Spreadsheet + "mergeCell", new XAttribute("ref", range)));

        AddMergedBannerRow(sheetData, 1, 20.0, "Tecnológico Nacional de México Campus Monclova", 142, pctColIdx);
        Merge($"A1:{pctCol}1");
        AddMergedBannerRow(sheetData, 3, 19.0, $"TUTORÍA GRUPAL    GRUPO: {Text(header, "groupName")}", 140, pctColIdx);
        Merge($"A3:{pctCol}3");
        AddMergedBannerRow(sheetData, 4, 18.0, $"PERIODO: {Text(header, "periodLabel")}", 143, pctColIdx);
        Merge($"A4:{pctCol}4");
        AddMergedBannerRow(sheetData, 5, 18.0, $"DOCENTE: {tutor}", 143, pctColIdx);
        Merge($"A5:{pctCol}5");
        AddMergedBannerRow(sheetData, 6, 12.0, "", 144, pctColIdx);
        Merge($"A6:{pctCol}6");

        var row7 = CreateRow(7, 22.0);
        AddStyledCell(row7, "A7", "No.", 140);
        AddStyledCell(row7, "B7", "NOMBRE DEL ALUMNO", 140);
        for (var s = 0; s < sessionCount; s++)
            AddStyledCell(row7, $"{ExcelCol(3 + s)}7", s == 0 ? $"ASISTENCIA DEL MES DE: {month}" : "", 141);
        AddStyledCell(row7, $"{pctCol}7", "% ASISTENCIA", 140);
        sheetData.Add(row7);

        var row8 = CreateRow(8, 76.0);
        AddStyledCell(row8, "A8", "", 140);
        AddStyledCell(row8, "B8", "", 140);
        for (var s = 0; s < sessionCount; s++)
        {
            var col = ExcelCol(3 + s);
            var formattedDate = FormatSessionDateEs(sessionDates[s]);
            var label = string.IsNullOrWhiteSpace(formattedDate) ? $"S{s + 1}" : $"S{s + 1} - {formattedDate}";
            AddStyledCell(row8, $"{col}8", label, s == sessionCount - 1 ? 69 : 68);
        }
        AddStyledCell(row8, $"{pctCol}8", "", 140);
        sheetData.Add(row8);

        Merge("A7:A8");
        Merge("B7:B8");
        if (sessionCount > 1)
            Merge($"C7:{lastSessCol}7");
        Merge($"{pctCol}7:{pctCol}8");

        var totalRows = Math.Max(items.Length, 20);
        for (var i = 0; i < totalRows; i++)
        {
            var rNum = 9 + i;
            var rEl = CreateRow(rNum, 19.0);
            if (i < items.Length)
            {
                var stu = items[i];
                AddStyledCell(rEl, $"A{rNum}", (i + 1).ToString(CultureInfo.InvariantCulture), 70, numeric: true);
                AddStyledCell(rEl, $"B{rNum}", Text(stu, "studentName"), 67);

                var marksArr = ReadObject(stu, "sessions");
                var present = 0;
                for (var s = 0; s < sessionCount; s++)
                {
                    bool attended;
                    if (marksArr.ValueKind == JsonValueKind.Array && s < marksArr.GetArrayLength())
                        attended = marksArr[s].ValueKind == JsonValueKind.True;
                    else
                        attended = ReadObject(stu, $"s{s + 1}").ValueKind == JsonValueKind.True;
                    if (attended) present++;
                    // Estilo 17: Calibri centrado con bordes (evita Wingdings del estilo 33)
                    AddStyledCell(rEl, $"{ExcelCol(3 + s)}{rNum}", attended ? "\u2713" : "\u2715", 17);
                }
                var pct = sessionCount > 0 ? (int)Math.Round(100.0 * present / sessionCount) : 0;
                var formula = $"ROUND(COUNTIF(C{rNum}:{lastSessCol}{rNum},\"\u2713\")/{sessionCount}*100,0)&\"%\"";
                AddFormulaCell(rEl, $"{pctCol}{rNum}", formula, $"{pct}%", 70);
            }
            else
            {
                AddStyledCell(rEl, $"A{rNum}", (i + 1).ToString(CultureInfo.InvariantCulture), 70, numeric: true);
                AddStyledCell(rEl, $"B{rNum}", "", 67);
                for (var s = 0; s < sessionCount; s++)
                    AddStyledCell(rEl, $"{ExcelCol(3 + s)}{rNum}", "", 17);
                AddStyledCell(rEl, $"{pctCol}{rNum}", "", 70);
            }
            sheetData.Add(rEl);
        }

        merges.SetAttributeValue("count", merges.Elements().Count());
        var cols = new XElement(Spreadsheet + "cols",
            new XElement(Spreadsheet + "col", new XAttribute("min", 1), new XAttribute("max", 1), new XAttribute("width", 4.5), new XAttribute("customWidth", 1)),
            new XElement(Spreadsheet + "col", new XAttribute("min", 2), new XAttribute("max", 2), new XAttribute("width", 38.5), new XAttribute("customWidth", 1)),
            new XElement(Spreadsheet + "col", new XAttribute("min", 3), new XAttribute("max", 2 + sessionCount), new XAttribute("width", 11.5), new XAttribute("customWidth", 1)),
            new XElement(Spreadsheet + "col", new XAttribute("min", pctColIdx), new XAttribute("max", pctColIdx), new XAttribute("width", 13.0), new XAttribute("customWidth", 1)));

        var sheetPr = worksheetRoot.Element(Spreadsheet + "sheetPr");
        if (sheetPr is null)
        {
            sheetPr = new XElement(Spreadsheet + "sheetPr");
            worksheetRoot.AddFirst(sheetPr);
        }
        var pageSetUpPr = sheetPr.Element(Spreadsheet + "pageSetUpPr");
        if (pageSetUpPr is null)
        {
            pageSetUpPr = new XElement(Spreadsheet + "pageSetUpPr");
            sheetPr.Add(pageSetUpPr);
        }
        pageSetUpPr.SetAttributeValue("fitToPage", "1");

        worksheetRoot.Element(Spreadsheet + "dimension")?.SetAttributeValue("ref", $"A1:{pctCol}{8 + totalRows}");
        worksheetRoot.Element(Spreadsheet + "cols")?.ReplaceWith(cols);
        worksheetRoot.Element(Spreadsheet + "sheetData")?.ReplaceWith(sheetData);
        var existingMerges = worksheetRoot.Element(Spreadsheet + "mergeCells");
        if (existingMerges is not null)
            existingMerges.ReplaceWith(merges);
        else
            worksheetRoot.Element(Spreadsheet + "sheetData")!.AddAfterSelf(merges);

        var pageSetup = worksheetRoot.Element(Spreadsheet + "pageSetup");
        if (pageSetup is not null)
        {
            pageSetup.SetAttributeValue("orientation", "landscape");
            pageSetup.SetAttributeValue("fitToWidth", "1");
            pageSetup.SetAttributeValue("fitToHeight", "0");
            pageSetup.SetAttributeValue("scale", null);
        }
        else
        {
            worksheetRoot.Add(new XElement(Spreadsheet + "pageSetup",
                new XAttribute("paperSize", "1"),
                new XAttribute("orientation", "landscape"),
                new XAttribute("fitToWidth", "1"),
                new XAttribute("fitToHeight", "0")));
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

    private static readonly string[] Anexo14IncidenceHeaders =
    [
        "1.- COMPETENCIA NO ALCANZADA",
        "2.- INASISTENCIAS",
        "3.- INDISCIPLINA",
        "4.- NO ENTREGA TRABAJOS/PRÁCTICAS",
        "5.- APOYO PSICOLÓGICO",
        "6.- APOYO ECONÓMICO (BECA)",
        "7.- OTRO"
    ];

    public async Task<byte[]?> ExportAnexo14DynamicAsync(DeliverableFormTask task, CancellationToken cancellationToken)
    {
        using var output = await OpenAsync(environment, configuration, MonthlyTemplate, cancellationToken);
        if (output is null)
            return null;

        var form = task.FormPayload;
        var subjects = ArrayItems(form, "subjects")
            .Select((s, i) =>
            {
                var txt = s.ValueKind == JsonValueKind.String ? s.GetString()?.Trim() : "";
                return string.IsNullOrWhiteSpace(txt) ? $"ASIGNATURA {i + 1}" : txt;
            })
            .ToArray();
        if (subjects.Length == 0)
            subjects = ["ASIGNATURA 1"];

        var students = ArrayItems(form, "students");
        var tutorName = Text(form, "tutorName");
        if (string.IsNullOrWhiteSpace(tutorName))
            tutorName = task.PrefilledData.GetValueOrDefault("docente_nombre", "");
        var coordinatorName = Text(form, "coordinatorName");
        if (string.IsNullOrWhiteSpace(coordinatorName))
            coordinatorName = task.CoordinatorSignerName ?? "";
        var instituteName = Text(form, "instituteName");
        if (string.IsNullOrWhiteSpace(instituteName))
            instituteName = "Tecnológico Nacional de México Campus Monclova";

        var tutorSigned = ReadObject(form, "tutorSignatureConfirmed").ValueKind == JsonValueKind.True;
        var tutorSigDataUrl = tutorSigned
            ? (!string.IsNullOrWhiteSpace(Text(form, "signatureDataUrl"))
                ? Text(form, "signatureDataUrl")
                : task.TutorDigitalSignatureDataUrl)
            : null;
        var coordSigDataUrl = task.CoordinatorSignedAt is not null ? task.CoordinatorDigitalSignatureDataUrl : null;

        var tutorImg = !string.IsNullOrWhiteSpace(tutorSigDataUrl) ? WordTemplateDocument.ReadSignature(tutorSigDataUrl!) : null;
        var coordImg = !string.IsNullOrWhiteSpace(coordSigDataUrl) ? WordTemplateDocument.ReadSignature(coordSigDataUrl!) : null;
        var hasDrawing = tutorImg is not null || coordImg is not null;

        var totalSubCols = subjects.Length * 7;
        var obsColIdx = 4 + totalSubCols; // 1-based column index for Observaciones individuales
        var lastColRef = ExcelCol(obsColIdx);

        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            // Conserva únicamente la hoja oficial "ANEXO 14 Trayectoria Academica" (sheet1) con todos sus estilos
            RetainSingleSheet(archive, FollowUpWorkbook.MonthlyTabs, FollowUpWorkbook.MonthlyTabs[0].TabKey);

            const string sheetPath = "xl/worksheets/sheet1.xml";
            var wsDoc = ReadXml(archive, sheetPath);
            var wsRoot = wsDoc.Root!;

            var sheetData = new XElement(Spreadsheet + "sheetData");
            var merges = new XElement(Spreadsheet + "mergeCells");
            void Merge(string range) => merges.Add(new XElement(Spreadsheet + "mergeCell", new XAttribute("ref", range)));

            // Filas 1..4: Encabezado institucional oficial TecNM (estilos 78, 79, 79, 80 de la plantilla)
            AddMergedBannerRow(sheetData, 1, 25.8, "ANEXO 14", 78, obsColIdx);
            Merge($"A1:{lastColRef}1");
            AddMergedBannerRow(sheetData, 2, 21.0, "FORMATO DE SEGUIMIENTO DE LA TRAYECTORIA ACADÉMICA", 79, obsColIdx);
            Merge($"A2:{lastColRef}2");
            AddMergedBannerRow(sheetData, 3, 21.0, "PROGRAMA INSTITUCIONAL DE TUTORÍAS", 79, obsColIdx);
            Merge($"A3:{lastColRef}3");
            AddMergedBannerRow(sheetData, 4, 18.0, $"INSTITUTO TECNOLÓGICO DE: {instituteName}", 80, obsColIdx);
            Merge($"A4:{lastColRef}4");

            // Filas 6..7: CARRERA / SEMESTRE + Encabezados de N asignaturas + OBSERVACIONES INDIVIDUALES
            var row6 = CreateRow(6, 24.75);
            AddStyledCell(row6, "A6", "CARRERA:", 73);
            AddStyledCell(row6, "B6", "", 73);
            AddStyledCell(row6, "C6", Text(form, "career"), 13);
            Merge("A6:B6");

            var row7 = CreateRow(7, 24.75);
            AddStyledCell(row7, "A7", "SEMESTRE:", 73);
            AddStyledCell(row7, "B7", "", 73);
            AddStyledCell(row7, "C7", Text(form, "semester"), 13);
            Merge("A7:B7");

            for (var s = 0; s < subjects.Length; s++)
            {
                var startCol = 4 + s * 7;
                var endCol = startCol + 6;
                for (var c = startCol; c <= endCol; c++)
                {
                    var col = ExcelCol(c);
                    AddStyledCell(row6, $"{col}6", c == startCol ? subjects[s] : "", 76);
                    AddStyledCell(row7, $"{col}7", "", 76);
                }
                Merge($"{ExcelCol(startCol)}6:{ExcelCol(endCol)}7");
            }
            AddStyledCell(row6, $"{lastColRef}6", "OBSERVACIONES INDIVIDUALES", 77);
            AddStyledCell(row7, $"{lastColRef}7", "", 77);
            Merge($"{lastColRef}6:{lastColRef}12");
            sheetData.Add(row6, row7);

            // Filas 8..11: Evaluación parcial, Mes, Tutor, Grupo/Aula + 7 subcolumnas verticales por asignatura
            var groupAula = string.IsNullOrWhiteSpace(Text(form, "classroom"))
                ? Text(form, "groupName")
                : $"{Text(form, "groupName")}   |   Aula: {Text(form, "classroom")}";

            (int RowNum, double Height, string Label, int LabelStyle, string Value, int ValueStyle)[] metaRows =
            [
                (8, 48.75, "EVALUACIÓN PARCIAL: (NIVEL DE DESEMPEÑO)", 74, Text(form, "partialEvaluation"), 14),
                (9, 24.75, "MES:", 73, Text(form, "monthLabel"), 15),
                (10, 24.75, "TUTOR:", 73, tutorName, 16),
                (11, 24.75, "GRUPO / AULA:", 73, groupAula, 4)
            ];

            foreach (var meta in metaRows)
            {
                var rEl = CreateRow(meta.RowNum, meta.Height);
                AddStyledCell(rEl, $"A{meta.RowNum}", meta.Label, meta.LabelStyle);
                AddStyledCell(rEl, $"B{meta.RowNum}", "", meta.LabelStyle);
                AddStyledCell(rEl, $"C{meta.RowNum}", meta.Value, meta.ValueStyle);
                Merge($"A{meta.RowNum}:B{meta.RowNum}");

                for (var s = 0; s < subjects.Length; s++)
                {
                    for (var c = 0; c < 7; c++)
                    {
                        var col = ExcelCol(4 + s * 7 + c);
                        AddStyledCell(rEl, $"{col}{meta.RowNum}", meta.RowNum == 8 ? Anexo14IncidenceHeaders[c] : "", 75);
                    }
                }
                AddStyledCell(rEl, $"{lastColRef}{meta.RowNum}", "", 77);
                sheetData.Add(rEl);
            }

            // Fila 12: No. de Control | NOMBRE DEL ESTUDIANTE + cierre de merges verticales 8..12
            var row12 = CreateRow(12, 27.75);
            AddStyledCell(row12, "A12", "No. de control", 81);
            AddStyledCell(row12, "B12", "", 82);
            AddStyledCell(row12, "C12", "NOMBRE DEL ESTUDIANTE", 66);
            Merge("A12:B12");
            for (var s = 0; s < subjects.Length; s++)
            {
                for (var c = 0; c < 7; c++)
                {
                    var col = ExcelCol(4 + s * 7 + c);
                    AddStyledCell(row12, $"{col}12", "", 75);
                    Merge($"{col}8:{col}12");
                }
            }
            AddStyledCell(row12, $"{lastColRef}12", "", 77);
            sheetData.Add(row12);

            // Filas 13+: Estudiantes (mínimo 20 filas para conservar formato oficial)
            var studentRowCount = Math.Max(students.Length, 20);
            var currentRow = 13;
            for (var i = 0; i < studentRowCount; i++)
            {
                var rEl = CreateRow(currentRow, 24.0);
                if (i < students.Length)
                {
                    var stu = students[i];
                    AddStyledCell(rEl, $"A{currentRow}", (i + 1).ToString(CultureInfo.InvariantCulture), 17, numeric: true);
                    AddStyledCell(rEl, $"B{currentRow}", Text(stu, "controlNumber"), 17);
                    AddStyledCell(rEl, $"C{currentRow}", Text(stu, "studentName"), 18);

                    var inc = ReadObject(stu, "incidencesBySubject");
                    for (var s = 0; s < subjects.Length; s++)
                    {
                        var marked = ArrayItems(inc, s.ToString(CultureInfo.InvariantCulture))
                            .Where(c => c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out _))
                            .Select(c => c.GetInt32())
                            .ToHashSet();
                        for (var code = 1; code <= 7; code++)
                        {
                            var col = ExcelCol(4 + s * 7 + (code - 1));
                            var cellStyle = (code == 1 || code == 7) ? 19 : 20;
                            AddStyledCell(rEl, $"{col}{currentRow}", marked.Contains(code) ? "X" : "", cellStyle);
                        }
                    }
                    AddStyledCell(rEl, $"{lastColRef}{currentRow}", Text(stu, "observations"), 18);
                }
                else
                {
                    AddStyledCell(rEl, $"A{currentRow}", (i + 1).ToString(CultureInfo.InvariantCulture), 17, numeric: true);
                    AddStyledCell(rEl, $"B{currentRow}", "", 17);
                    AddStyledCell(rEl, $"C{currentRow}", "", 18);
                    for (var s = 0; s < subjects.Length; s++)
                    {
                        for (var code = 1; code <= 7; code++)
                        {
                            var col = ExcelCol(4 + s * 7 + (code - 1));
                            var cellStyle = (code == 1 || code == 7) ? 19 : 20;
                            AddStyledCell(rEl, $"{col}{currentRow}", "", cellStyle);
                        }
                    }
                    AddStyledCell(rEl, $"{lastColRef}{currentRow}", "", 18);
                }
                sheetData.Add(rEl);
                currentRow++;
            }

            // Pie institucional oficial (Observaciones generales, Instrucciones, Sesiones, Notas, Fecha y Firmas)
            currentRow++;
            AddMergedBannerRow(sheetData, currentRow, 22.0, "OBSERVACIONES GENERALES (Descripción de la sesión, eventos y estrategia utilizada)", 73, obsColIdx);
            Merge($"A{currentRow}:{lastColRef}{currentRow}");
            currentRow++;

            AddMergedBannerRow(sheetData, currentRow, 42.0, Text(form, "observations"), 18, obsColIdx);
            Merge($"A{currentRow}:{lastColRef}{currentRow}");
            currentRow += 2;

            AddMergedBannerRow(sheetData, currentRow, 20.0, "INSTRUCCIONES DE LLENADO", 73, obsColIdx);
            Merge($"A{currentRow}:{lastColRef}{currentRow}");
            currentRow++;

            AddMergedBannerRow(sheetData, currentRow, 20.0,
                "Marque con una \"X\" en el espacio correspondiente a la incidencia del alumno en cada asignatura de acuerdo a la información recabada y anote en observaciones la descripción de la sesión.",
                18, obsColIdx);
            Merge($"A{currentRow}:{lastColRef}{currentRow}");
            currentRow++;

            AddMergedBannerRow(sheetData, currentRow, 22.0,
                $"Sesiones Individuales ({Text(form, "individualSessions")})     |     Sesiones grupales ({Text(form, "groupSessions")})",
                73, obsColIdx);
            Merge($"A{currentRow}:{lastColRef}{currentRow}");
            currentRow++;

            AddMergedBannerRow(sheetData, currentRow, 20.0, "NOTAS: ♦ Este reporte deberá ser llenado por el tutor.  ♦ Deberá ser entregado al Coordinador de Tutoría del Departamento Académico con copia para el tutor.  ♦ Anotar cada evento que dificulte el alcance de la competencia y qué estrategia se utilizó para lograrlo.", 18, obsColIdx);
            Merge($"A{currentRow}:{lastColRef}{currentRow}");
            currentRow += 2;

            AddMergedBannerRow(sheetData, currentRow, 20.0, $"Fecha: {Text(form, "reportDate")}", 73, obsColIdx);
            Merge($"A{currentRow}:{lastColRef}{currentRow}");
            currentRow += 2;

            var sigAnchorRow = currentRow;
            var midColIdx = Math.Max(4, obsColIdx / 2);
            var midColRef = ExcelCol(midColIdx);
            var rightStartRef = ExcelCol(midColIdx + 1);

            AddSplitMergedRow(
                sheetData, sigAnchorRow, 24.0,
                $"Firma del tutor: {tutorName}",
                $"Firma del Coordinador de Tutoría del Departamento Académico: {coordinatorName}",
                73, midColIdx, obsColIdx);
            Merge($"A{sigAnchorRow}:{midColRef}{sigAnchorRow}");
            Merge($"{rightStartRef}{sigAnchorRow}:{lastColRef}{sigAnchorRow}");

            AddSplitMergedRow(
                sheetData, sigAnchorRow + 1, 20.0,
                tutorSigned ? "Firma del tutor confirmada." : "",
                task.CoordinatorSignedAt is not null ? "Autorizado y firmado por Coordinación." : "",
                18, midColIdx, obsColIdx);
            Merge($"A{sigAnchorRow + 1}:{midColRef}{sigAnchorRow + 1}");
            Merge($"{rightStartRef}{sigAnchorRow + 1}:{lastColRef}{sigAnchorRow + 1}");

            var finalRow = sigAnchorRow + 5;
            merges.SetAttributeValue("count", merges.Elements().Count());

            // Anchos de columna dinámicos fieles a la plantilla oficial
            var cols = new XElement(Spreadsheet + "cols",
                new XElement(Spreadsheet + "col", new XAttribute("min", 1), new XAttribute("max", 1), new XAttribute("width", 4.6), new XAttribute("customWidth", 1)),
                new XElement(Spreadsheet + "col", new XAttribute("min", 2), new XAttribute("max", 2), new XAttribute("width", 14.5), new XAttribute("customWidth", 1)),
                new XElement(Spreadsheet + "col", new XAttribute("min", 3), new XAttribute("max", 3), new XAttribute("width", 42.0), new XAttribute("customWidth", 1)),
                new XElement(Spreadsheet + "col", new XAttribute("min", 4), new XAttribute("max", 3 + totalSubCols), new XAttribute("width", 3.8), new XAttribute("customWidth", 1)),
                new XElement(Spreadsheet + "col", new XAttribute("min", obsColIdx), new XAttribute("max", obsColIdx), new XAttribute("width", 38.0), new XAttribute("customWidth", 1)));

            // Configuración de página horizontal con FitToWidth = 1 para lectura e impresión limpia
            var sheetPr = wsRoot.Element(Spreadsheet + "sheetPr");
            if (sheetPr is null)
            {
                sheetPr = new XElement(Spreadsheet + "sheetPr");
                wsRoot.AddFirst(sheetPr);
            }
            var pageSetUpPr = sheetPr.Element(Spreadsheet + "pageSetUpPr");
            if (pageSetUpPr is null)
            {
                pageSetUpPr = new XElement(Spreadsheet + "pageSetUpPr");
                sheetPr.Add(pageSetUpPr);
            }
            pageSetUpPr.SetAttributeValue("fitToPage", "1");

            var dimension = wsRoot.Element(Spreadsheet + "dimension");
            dimension?.SetAttributeValue("ref", $"A1:{lastColRef}{finalRow}");

            wsRoot.Element(Spreadsheet + "cols")?.ReplaceWith(cols);
            wsRoot.Element(Spreadsheet + "sheetData")?.ReplaceWith(sheetData);
            var existingMerges = wsRoot.Element(Spreadsheet + "mergeCells");
            if (existingMerges is not null)
                existingMerges.ReplaceWith(merges);
            else
                wsRoot.Element(Spreadsheet + "sheetData")!.AddAfterSelf(merges);

            var pageSetup = wsRoot.Element(Spreadsheet + "pageSetup");
            if (pageSetup is not null)
            {
                pageSetup.SetAttributeValue("orientation", "landscape");
                pageSetup.SetAttributeValue("fitToWidth", "1");
                pageSetup.SetAttributeValue("fitToHeight", "0");
                pageSetup.SetAttributeValue("scale", null);
            }
            else
            {
                wsRoot.Add(new XElement(Spreadsheet + "pageSetup",
                    new XAttribute("paperSize", "1"),
                    new XAttribute("orientation", "landscape"),
                    new XAttribute("fitToWidth", "1"),
                    new XAttribute("fitToHeight", "0")));
            }

            // Remueve dibujos previos de la hoja si existieran e inserta firmas digitales con rId2
            wsRoot.Elements(Spreadsheet + "drawing").Remove();
            if (hasDrawing)
            {
                const string sheetRelsPath = "xl/worksheets/_rels/sheet1.xml.rels";
                var sheetRels = archive.GetEntry(sheetRelsPath) is not null
                    ? ReadXml(archive, sheetRelsPath)
                    : new XDocument(new XElement(PackageRelationships + "Relationships"));

                var drawingRelId = "rIdAnexo14Drawing";
                sheetRels.Root!.Elements(PackageRelationships + "Relationship")
                    .Where(e => (string?)e.Attribute("Id") == drawingRelId)
                    .Remove();
                sheetRels.Root.Add(new XElement(PackageRelationships + "Relationship",
                    new XAttribute("Id", drawingRelId),
                    new XAttribute("Type", OfficeRelationships.NamespaceName + "/drawing"),
                    new XAttribute("Target", "../drawings/drawing1.xml")));
                WriteXml(archive, sheetRelsPath, sheetRels);

                wsRoot.Add(new XElement(Spreadsheet + "drawing", new XAttribute(OfficeRelationships + "id", drawingRelId)));

                const string contentTypesPath = "[Content_Types].xml";
                var ctDoc = ReadXml(archive, contentTypesPath);
                if (!ctDoc.Root!.Elements(ContentTypes + "Override").Any(e => (string?)e.Attribute("PartName") == "/xl/drawings/drawing1.xml"))
                {
                    ctDoc.Root.Add(new XElement(ContentTypes + "Override",
                        new XAttribute("PartName", "/xl/drawings/drawing1.xml"),
                        new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.drawing+xml")));
                }
                foreach (var ext in new[] { tutorImg?.Extension, coordImg?.Extension }.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct())
                {
                    if (!ctDoc.Root.Elements(ContentTypes + "Default").Any(e => string.Equals((string?)e.Attribute("Extension"), ext, StringComparison.OrdinalIgnoreCase)))
                    {
                        ctDoc.Root.AddFirst(new XElement(ContentTypes + "Default",
                            new XAttribute("Extension", ext!),
                            new XAttribute("ContentType", "image/" + ext)));
                    }
                }
                WriteXml(archive, contentTypesPath, ctDoc);

                XNamespace xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
                XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
                var drawingRels = new XElement(PackageRelationships + "Relationships");
                var wsDr = new XElement(xdr + "wsDr",
                    new XAttribute(XNamespace.Xmlns + "xdr", xdr.NamespaceName),
                    new XAttribute(XNamespace.Xmlns + "a", a.NamespaceName),
                    new XAttribute(XNamespace.Xmlns + "r", OfficeRelationships.NamespaceName));

                var anchorRowZero = sigAnchorRow + 1;
                if (tutorImg is not null)
                    AddExcelSignatureAnchor(archive, drawingRels, wsDr, xdr, a, tutorImg, "rId1", "firma-tutor-anexo14", "Firma del tutor", 0, anchorRowZero, 1);
                if (coordImg is not null)
                    AddExcelSignatureAnchor(archive, drawingRels, wsDr, xdr, a, coordImg, "rId2", "firma-coordinador-anexo14", "Firma del Coordinador", midColIdx, anchorRowZero, 2);

                WriteXml(archive, "xl/drawings/_rels/drawing1.xml.rels", new XDocument(drawingRels));
                WriteXml(archive, "xl/drawings/drawing1.xml", new XDocument(wsDr));
            }

            WriteXml(archive, sheetPath, wsDoc);
            EnsurePrintTitles(archive, "'ANEXO 14 Trayectoria Academica'!$1:$12");
        }

        return output.ToArray();
    }

    private static void EnsurePrintTitles(ZipArchive archive, string titleRange)
    {
        const string workbookPath = "xl/workbook.xml";
        var wbDoc = ReadXml(archive, workbookPath);
        var wbRoot = wbDoc.Root!;
        var sheetName = (string?)wbRoot.Element(Spreadsheet + "sheets")?.Elements(Spreadsheet + "sheet").FirstOrDefault()?.Attribute("name");
        var effectiveRange = !string.IsNullOrWhiteSpace(sheetName)
            ? $"'{sheetName.Replace("'", "''")}'!$1:$12"
            : titleRange;

        var definedNames = wbRoot.Element(Spreadsheet + "definedNames");
        if (definedNames is null)
        {
            definedNames = new XElement(Spreadsheet + "definedNames");
            var sheetsEl = wbRoot.Element(Spreadsheet + "sheets");
            if (sheetsEl is not null)
                sheetsEl.AddAfterSelf(definedNames);
            else
                wbRoot.Add(definedNames);
        }

        definedNames.Elements(Spreadsheet + "definedName")
            .Where(d => string.Equals((string?)d.Attribute("name"), "_xlnm.Print_Titles", StringComparison.OrdinalIgnoreCase)
                     || string.Equals((string?)d.Attribute("name"), "_xlnm.Print_Area", StringComparison.OrdinalIgnoreCase))
            .Remove();

        definedNames.Add(new XElement(Spreadsheet + "definedName",
            new XAttribute("name", "_xlnm.Print_Titles"),
            new XAttribute("localSheetId", "0"),
            effectiveRange));

        WriteXml(archive, workbookPath, wbDoc);
    }

    private static XElement CreateRow(int rowNum, double height) =>
        new(Spreadsheet + "row",
            new XAttribute("r", rowNum),
            new XAttribute("ht", height.ToString("0.##", CultureInfo.InvariantCulture)),
            new XAttribute("customHeight", "1"));

    private static void AddMergedBannerRow(XElement sheetData, int rowNum, double height, string text, int styleIndex, int totalCols)
    {
        var row = CreateRow(rowNum, height);
        for (var c = 1; c <= totalCols; c++)
            AddStyledCell(row, $"{ExcelCol(c)}{rowNum}", c == 1 ? text : "", styleIndex);
        sheetData.Add(row);
    }

    private static void AddSplitMergedRow(
        XElement sheetData, int rowNum, double height,
        string leftText, string rightText, int styleIndex, int midColIdx, int totalCols)
    {
        var row = CreateRow(rowNum, height);
        for (var c = 1; c <= totalCols; c++)
        {
            var val = c == 1 ? leftText : c == midColIdx + 1 ? rightText : "";
            AddStyledCell(row, $"{ExcelCol(c)}{rowNum}", val, styleIndex);
        }
        sheetData.Add(row);
    }

    private static void AddStyledCell(XElement row, string cellRef, string value, int styleIndex, bool numeric = false)
    {
        var cell = new XElement(Spreadsheet + "c",
            new XAttribute("r", cellRef),
            new XAttribute("s", styleIndex));
        if (!string.IsNullOrEmpty(value))
        {
            if (numeric && decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out _))
            {
                cell.Add(new XElement(Spreadsheet + "v", value));
            }
            else
            {
                cell.SetAttributeValue("t", "inlineStr");
                cell.Add(new XElement(Spreadsheet + "is",
                    new XElement(Spreadsheet + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), ToCellText(value))));
            }
        }
        row.Add(cell);
    }

    private static void AddFormulaCell(XElement row, string cellRef, string formula, string cachedValue, int styleIndex)
    {
        var cell = new XElement(Spreadsheet + "c",
            new XAttribute("r", cellRef),
            new XAttribute("s", styleIndex),
            new XAttribute("t", "str"),
            new XElement(Spreadsheet + "f", formula),
            new XElement(Spreadsheet + "v", cachedValue));
        row.Add(cell);
    }

    private static string FormatSessionDateEs(string raw)
    {
        var clean = raw?.Trim() ?? "";
        if (string.IsNullOrEmpty(clean)) return "";
        return DateOnly.TryParseExact(clean, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : clean;
    }

    private static void AddExcelSignatureAnchor(
        ZipArchive archive, XElement rels, XElement wsDr, XNamespace xdr, XNamespace a,
        WordTemplateDocument.SignatureImage img, string rId, string stem, string label, int colZero, int rowZero, int picId)
    {
        var media = $"media/{stem}.{img.Extension}";
        archive.GetEntry("xl/" + media)?.Delete();
        using (var s = archive.CreateEntry("xl/" + media).Open())
            s.Write(img.Bytes);

        rels.Add(new XElement(PackageRelationships + "Relationship",
            new XAttribute("Id", rId),
            new XAttribute("Type", OfficeRelationships.NamespaceName + "/image"),
            new XAttribute("Target", "../" + media)));

        var scale = Math.Min(1800000d / img.Width, 600000d / img.Height);
        var cx = Math.Max(1, (long)(img.Width * scale));
        var cy = Math.Max(1, (long)(img.Height * scale));

        wsDr.Add(new XElement(xdr + "oneCellAnchor",
            new XElement(xdr + "from",
                new XElement(xdr + "col", colZero),
                new XElement(xdr + "colOff", 0),
                new XElement(xdr + "row", rowZero),
                new XElement(xdr + "rowOff", 0)),
            new XElement(xdr + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy)),
            new XElement(xdr + "pic",
                new XElement(xdr + "nvPicPr",
                    new XElement(xdr + "cNvPr", new XAttribute("id", picId), new XAttribute("name", label)),
                    new XElement(xdr + "cNvPicPr", new XElement(a + "picLocks", new XAttribute("noChangeAspect", "1")))),
                new XElement(xdr + "blipFill",
                    new XElement(a + "blip", new XAttribute(OfficeRelationships + "embed", rId)),
                    new XElement(a + "stretch", new XElement(a + "fillRect"))),
                new XElement(xdr + "spPr",
                    new XElement(a + "xfrm",
                        new XElement(a + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                        new XElement(a + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                    new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst")))),
            new XElement(xdr + "clientData")));
    }

    private static string ExcelCol(int oneBased)
    {
        var sb = new StringBuilder();
        var n = oneBased;
        while (n > 0)
        {
            n--;
            sb.Insert(0, (char)('A' + (n % 26)));
            n /= 26;
        }
        return sb.ToString();
    }
}
