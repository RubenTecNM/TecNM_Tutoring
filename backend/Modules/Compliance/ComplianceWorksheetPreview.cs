using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using static TecNM.Api.Modules.Compliance.OfficeTemplatePackage;

namespace TecNM.Api.Modules.Compliance;

public sealed record WorksheetPreviewCell(int Row, int Column, string Text);
public sealed record WorksheetPreviewMerge(int Row, int Column, int RowSpan, int ColumnSpan);
public sealed record WorksheetPreviewSheet(string Name, int RowCount, int ColumnCount, bool Truncated,
    IReadOnlyList<WorksheetPreviewCell> Cells, IReadOnlyList<WorksheetPreviewMerge> Merges);

internal static class ComplianceWorksheetPreview
{
    private const int MaxRows = 200;
    private const int MaxColumns = 64;
    private static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    internal static IReadOnlyList<WorksheetPreviewSheet> Read(byte[] content)
    {
        using var stream = new MemoryStream(content, writable: false);
        using var workbook = new ZipArchive(stream, ZipArchiveMode.Read);
        var relationships = ReadXml(workbook, "xl/_rels/workbook.xml.rels")
            .Root!.Elements(PackageRelationships + "Relationship")
            .Where(relation => ((string?)relation.Attribute("Type"))?.EndsWith("/worksheet", StringComparison.Ordinal) == true)
            .ToDictionary(relation => (string)relation.Attribute("Id")!, relation => (string)relation.Attribute("Target")!);
        var sharedStrings = workbook.GetEntry("xl/sharedStrings.xml") is not null
            ? ReadXml(workbook, "xl/sharedStrings.xml").Root!.Elements(Spreadsheet + "si").Select(ReadText).ToArray()
            : [];
        return ReadXml(workbook, "xl/workbook.xml").Root!.Element(Spreadsheet + "sheets")!
            .Elements(Spreadsheet + "sheet")
            .Where(sheet => (string?)sheet.Attribute("state") is null or "visible")
            .Select(sheet =>
            {
                var target = relationships[(string)sheet.Attribute(OfficeRelationships + "id")!];
                var path = target.StartsWith('/') ? target[1..] : $"xl/{target}";
                return ReadSheet((string)sheet.Attribute("name")!, ReadXml(workbook, path), sharedStrings);
            }).ToArray();
    }

    private static WorksheetPreviewSheet ReadSheet(string name, XDocument sheet, string[] sharedStrings)
    {
        var cells = new List<WorksheetPreviewCell>();
        var truncated = false;
        foreach (var cell in sheet.Descendants(Spreadsheet + "c"))
        {
            var value = CellText(cell, sharedStrings);
            if (value.Length == 0 || !TryCellPosition((string?)cell.Attribute("r"), out var row, out var column))
                continue;

            if (row > MaxRows || column > MaxColumns)
            {
                truncated = true;
                continue;
            }

            cells.Add(new(row, column, value));
        }

        var rowCount = cells.Count == 0 ? 0 : cells.Max(cell => cell.Row);
        var columnCount = cells.Count == 0 ? 0 : cells.Max(cell => cell.Column);
        var anchors = cells.Select(cell => (cell.Row, cell.Column)).ToHashSet();
        var merges = new List<WorksheetPreviewMerge>();
        foreach (var range in sheet.Descendants(Spreadsheet + "mergeCell"))
        {
            var reference = ((string?)range.Attribute("ref"))?.Split(':', 2);
            if (reference is not { Length: 2 }
                || !TryCellPosition(reference[0], out var row, out var column)
                || !anchors.Contains((row, column))
                || !TryCellPosition(reference[1], out var lastRow, out var lastColumn)
                || lastRow < row || lastColumn < column)
                continue;

            lastRow = Math.Min(lastRow, MaxRows);
            lastColumn = Math.Min(lastColumn, MaxColumns);
            rowCount = Math.Max(rowCount, lastRow);
            columnCount = Math.Max(columnCount, lastColumn);
            merges.Add(new(row, column, lastRow - row + 1, lastColumn - column + 1));
        }

        return new(name, rowCount, columnCount, truncated, cells, merges);
    }

    private static string CellText(XElement cell, string[] sharedStrings)
    {
        var value = (string?)cell.Element(Spreadsheet + "v") ?? "";
        return (string?)cell.Attribute("t") switch
        {
            "inlineStr" => ReadText(cell.Element(Spreadsheet + "is")),
            "s" when int.TryParse(value, CultureInfo.InvariantCulture, out var index)
                && index >= 0 && index < sharedStrings.Length => sharedStrings[index],
            "b" => value == "1" ? "Sí" : "No",
            _ => value
        };
    }

    private static string ReadText(XElement? item) =>
        item is null ? "" : string.Concat(item.Descendants(Spreadsheet + "t").Select(text => text.Value));

    private static bool TryCellPosition(string? reference, out int row, out int column)
    {
        row = 0;
        column = 0;
        if (string.IsNullOrEmpty(reference))
            return false;

        var address = reference.AsSpan();
        var prefix = 0;
        while (prefix < address.Length && prefix < 3 && address[prefix] is >= 'A' and <= 'Z')
            column = column * 26 + address[prefix++] - 'A' + 1;

        return column > 0 && int.TryParse(address[prefix..], NumberStyles.None, CultureInfo.InvariantCulture, out row) && row > 0;
    }
}
