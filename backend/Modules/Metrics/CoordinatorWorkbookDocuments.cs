using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using TecNM.Api.Modules.Compliance;
using static TecNM.Api.Modules.Compliance.OfficeTemplatePackage;

namespace TecNM.Api.Modules.Metrics;

public sealed class CoordinatorWorkbookDocuments(CoordinatorMatrixService matrix, SemesterReportService semester,
    IWebHostEnvironment environment, IConfiguration configuration)
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string WorkbookPath = "xl/workbook.xml";
    private const string RelationshipsPath = "xl/_rels/workbook.xml.rels";
    private const string ContentTypesPath = "[Content_Types].xml";
    private const string StringsPath = "xl/sharedStrings.xml";
    internal static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public async Task<ComplianceDocument?> GenerateAsync(string workbookId, string? tabKey, bool forPdf,
        CancellationToken cancellationToken)
    {
        var separator = workbookId.IndexOf('-');
        if (separator < 1 || !int.TryParse(workbookId.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture,
                out var periodId) || periodId <= 0)
            return null;

        var workbook = workbookId[..separator] switch
        {
            "matrix" => await matrix.GetWorkbookAsync(periodId, cancellationToken),
            "semester" => await semester.GetWorkbookAsync(periodId, cancellationToken),
            _ => null
        };
        if (workbook is null || workbook.Id != workbookId)
            return null;

        var tabs = workbook.Tabs.Where(tab => tabKey is null || tab.TabKey == tabKey).ToArray();
        if (tabs.Length == 0)
            return null;

        using var stream = await OpenAsync(environment, configuration, workbook.TemplateFileName, cancellationToken)
            ?? throw new InvalidDataException("No está disponible la plantilla de coordinación.");
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
            FillWorkbook(archive, tabs, tabKey is not null, forPdf);

        var draft = workbookId.StartsWith("semester-", StringComparison.Ordinal) && workbook.Status != "Finalized";
        var formatSlug = workbook.FormatKey == "MatrizControlCoordinacion" ? "Matriz-Control" : "Reporte-Semestral";
        var periodRaw = workbook.Tabs.FirstOrDefault()?.PrefilledData.GetValueOrDefault("periodo")?.ToString()
            ?? $"Periodo-{periodId}";
        var periodSlug = ComplianceDocumentExport.SanitizeSegment(periodRaw);
        var deliverySlug = workbook.FormatKey == "ReporteSemestralCoordinador" ? "Entrega5" : null;
        var sheetSlug = !string.IsNullOrWhiteSpace(tabKey) ? ComplianceDocumentExport.SanitizeSegment(tabKey) : null;
        var parts = new[] { formatSlug, periodSlug, "Coordinacion", deliverySlug, sheetSlug }
            .Where(part => !string.IsNullOrWhiteSpace(part));
        var fileName = $"{(draft ? "Borrador_" : "")}{string.Join("_", parts)}.xlsx";
        return new(stream.ToArray(), ExcelContentType, fileName);
    }

    private static void FillWorkbook(ZipArchive archive, CoordinatorWorkbookTab[] tabs, bool singleSheet, bool forPdf)
    {
        var workbook = ReadXml(archive, WorkbookPath);
        var relationships = ReadXml(archive, RelationshipsPath);
        var contentTypes = ReadXml(archive, ContentTypesPath);
        var sheets = workbook.Root!.Element(Spreadsheet + "sheets")!.Elements().ToArray();
        var retained = new List<XDocument>();
        foreach (var sheet in sheets)
        {
            var id = (string)sheet.Attribute(OfficeRelationships + "id")!;
            var relationship = relationships.Root!.Elements().Single(item => (string?)item.Attribute("Id") == id);
            var target = (string)relationship.Attribute("Target")!;
            var path = target.StartsWith('/') ? target[1..] : $"xl/{target}";
            var tab = tabs.SingleOrDefault(item => item.ExcelSheetName == (string?)sheet.Attribute("name"));
            if (tab is null)
            {
                if (!singleSheet)
                    throw new InvalidDataException("La plantilla contiene una hoja desconocida.");
                sheet.Remove();
                relationship.Remove();
                archive.GetEntry(path)?.Delete();
                archive.GetEntry($"xl/worksheets/_rels/{Path.GetFileName(path)}.rels")?.Delete();
                contentTypes.Root!.Elements().Single(item => (string?)item.Attribute("PartName") == $"/{path}").Remove();
                continue;
            }

            var worksheet = ReadXml(archive, path);
            CoordinatorWorksheetFields.Fill(worksheet, tab);
            if (tab.TabKey is "primero_y_tercero" or "quinto_y_septimo")
                sheet.SetAttributeValue("name", tab.Label.Replace('º', '°'));
            if (singleSheet)
            {
                var view = worksheet.Root!.Element(Spreadsheet + "sheetViews")?.Element(Spreadsheet + "sheetView");
                view?.SetAttributeValue("tabSelected", "1");
            }
            if (forPdf)
                FitPageWidth(worksheet.Root!);

            retained.Add(worksheet);
            WriteXml(archive, path, worksheet);
        }

        if (retained.Count != tabs.Length)
            throw new InvalidDataException("Faltan hojas de coordinación en la plantilla.");

        if (singleSheet)
        {
            var view = workbook.Root.Element(Spreadsheet + "bookViews")?.Element(Spreadsheet + "workbookView");
            view?.SetAttributeValue("activeTab", 0);
            view?.SetAttributeValue("firstSheet", 0);
        }

        // Empty and removed cells must not leave example names in the string table.
        if (archive.GetEntry(StringsPath) is not null)
        {
            var strings = ReadXml(archive, StringsPath);
            var used = retained.SelectMany(sheet => sheet.Descendants(Spreadsheet + "c"))
                .Where(cell => (string?)cell.Attribute("t") == "s")
                .Select(cell => (int?)cell.Element(Spreadsheet + "v")).OfType<int>().ToHashSet();
            foreach (var (element, index) in strings.Root!.Elements(Spreadsheet + "si").Select((item, index) => (item, index)))
                if (!used.Contains(index))
                    element.ReplaceNodes(new XElement(Spreadsheet + "t", ""));
            WriteXml(archive, StringsPath, strings);
        }

        WriteXml(archive, WorkbookPath, workbook);
        WriteXml(archive, RelationshipsPath, relationships);
        WriteXml(archive, ContentTypesPath, contentTypes);
    }

    private static void FitPageWidth(XElement sheet)
    {
        var properties = sheet.Element(Spreadsheet + "sheetPr");
        if (properties is null)
        {
            properties = new XElement(Spreadsheet + "sheetPr");
            sheet.AddFirst(properties);
        }

        var setupProperties = properties.Element(Spreadsheet + "pageSetUpPr");
        if (setupProperties is null)
        {
            setupProperties = new XElement(Spreadsheet + "pageSetUpPr");
            properties.Add(setupProperties);
        }
        setupProperties.SetAttributeValue("fitToPage", "1");

        var setup = sheet.Element(Spreadsheet + "pageSetup");
        if (setup is null)
        {
            setup = new XElement(Spreadsheet + "pageSetup");
            sheet.Element(Spreadsheet + "pageMargins")!.AddAfterSelf(setup);
        }
        setup.SetAttributeValue("orientation", "landscape");
        setup.SetAttributeValue("fitToWidth", "1");
        setup.SetAttributeValue("fitToHeight", "0");
    }
}
