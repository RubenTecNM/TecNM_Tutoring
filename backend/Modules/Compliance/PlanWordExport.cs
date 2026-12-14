using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using static TecNM.Api.Modules.Compliance.OfficeTemplatePackage;
using static TecNM.Api.Modules.Compliance.WordTemplateDocument;

namespace TecNM.Api.Modules.Compliance;

public sealed partial class PlanWordExport(IWebHostEnvironment environment, IConfiguration configuration)
{
    private const string Template = "FORMATO PLAN DE TRABAJO TUTORIAS ene-junio-26.docx";
    private const string DocumentPath = "word/document.xml";

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiWhitespace();

    public async Task<byte[]?> ExportAsync(DeliverableFormTask task, CancellationToken cancellationToken)
    {
        using var output = await OpenAsync(environment, configuration, Template, cancellationToken);
        if (output is null)
            return null;

        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            var document = ReadXml(archive, DocumentPath);
            var body = document.Root!.Element(Word + "body")!;
            var form = task.FormPayload;

            var groupSemester = Fallback(Text(form, "groupSemester"),
                JoinNonEmpty(" · ", task.PrefilledData.GetValueOrDefault("grupo", ""), task.PrefilledData.GetValueOrDefault("semestre", "")));
            var semesterLabel = Fallback(Text(form, "semesterLabel"), task.PrefilledData.GetValueOrDefault("periodo", ""));
            var career = Fallback(Text(form, "career"), task.PrefilledData.GetValueOrDefault("carrera", ""));
            var shift = Fallback(Text(form, "shift"), task.PrefilledData.GetValueOrDefault("turno", ""));

            SetLabeledParagraph(FindParagraph(body, "Grupo:"),
                ("Grupo: ", true), (groupSemester, false), ("      Periodo: ", true), (semesterLabel, false));
            SetLabeledParagraph(FindParagraph(body, "Carrera:"),
                ("Carrera: ", true), (career, false));
            SetLabeledParagraph(FindParagraph(body, "Turno:"),
                ("Turno: ", true), (shift, false));

            var objParagraph = NextParagraph(FindParagraph(body, "Objetivo General del Curso:"));
            SetCleanParagraph(objParagraph, Text(form, "generalObjective"), fontSizeHalfPt: 20, bold: false);

            FillSessions(body, Property(form, "sessions"));

            var notes = Text(form, "monthlyActivitiesNotes");
            var monthly = FindParagraph(body, "Además de las actividades indicadas");
            var afterMonthly = NextParagraph(monthly);
            if (!string.IsNullOrWhiteSpace(notes))
                SetCleanParagraph(afterMonthly, $"Notas adicionales: {notes}", fontSizeHalfPt: 19, bold: false);
            else if (Property(form, "monthlyActivitiesConfirmed").ValueKind == JsonValueKind.True)
                SetCleanParagraph(afterMonthly, "Actividades mensuales normativas confirmadas por el tutor.", fontSizeHalfPt: 18, bold: false);

            var tutor = FindParagraph(body, "TUTOR:");
            var name = Fallback(Text(form, "tutorName"), task.PrefilledData.GetValueOrDefault("docente_nombre", ""));
            SetLabeledParagraph(tutor, ("TUTOR: ", true), (name, false));

            var confirmation = NextParagraph(tutor);
            var imageParagraph = NextParagraph(confirmation);
            WriteSignature(archive, document, confirmation, imageParagraph, form, task.TutorDigitalSignatureDataUrl);
            if (task.CoordinatorSignedAt is not null)
                WriteCoordinatorSignature(archive, document, imageParagraph, task.CoordinatorSignerName, task.CoordinatorDigitalSignatureDataUrl);

            WriteXml(archive, DocumentPath, document);
        }
        return output.ToArray();
    }

    private static void FillSessions(XElement body, JsonElement sessions)
    {
        var saved = sessions.ValueKind == JsonValueKind.Array ? sessions.EnumerateArray().ToArray() : [];
        var table = body.Element(Word + "tbl")!;

        // Ajusta anchos proporcionales (misma suma total 10819 dxa) para que las fechas no se rompan abruptamente
        int[] colWidths = [1560, 1780, 3360, 4119];
        var tblGrid = table.Element(Word + "tblGrid");
        if (tblGrid is not null)
        {
            tblGrid.RemoveNodes();
            foreach (var w in colWidths)
                tblGrid.Add(new XElement(Word + "gridCol", new XAttribute(Word + "w", w)));
        }

        var tblPr = table.Element(Word + "tblPr");
        if (tblPr is not null)
        {
            tblPr.Elements(Word + "tblCellMar").Remove();
            var look = tblPr.Element(Word + "tblLook");
            var cellMar = new XElement(Word + "tblCellMar",
                new XElement(Word + "top", new XAttribute(Word + "w", "50"), new XAttribute(Word + "type", "dxa")),
                new XElement(Word + "left", new XAttribute(Word + "w", "80"), new XAttribute(Word + "type", "dxa")),
                new XElement(Word + "bottom", new XAttribute(Word + "w", "50"), new XAttribute(Word + "type", "dxa")),
                new XElement(Word + "right", new XAttribute(Word + "w", "80"), new XAttribute(Word + "type", "dxa")));
            if (look is not null) look.AddBeforeSelf(cellMar);
            else tblPr.Add(cellMar);
        }

        var allRows = table.Elements(Word + "tr").ToArray();
        if (allRows.Length == 0)
            return;

        // Encabezado repetible en cada página (tblHeader + cantSplit en orden OOXML estricto)
        ConfigureRowProps(allRows[0], repeatHeader: true);
        var headerCells = allRows[0].Elements(Word + "tc").ToArray();
        string[] headerLabels = ["Núm. y fecha de sesión", "Título de la sesión", "Objetivo de la sesión", "Actividades estratégicas"];
        for (var c = 0; c < Math.Min(headerCells.Length, 4); c++)
        {
            SetCellWidth(headerCells[c], colWidths[c]);
            SetCellParagraphs(headerCells[c], headerLabels[c], fontSizeHalfPt: 18, bold: true, center: true);
        }

        var dataRows = allRows.Skip(1).ToArray();
        for (var index = 0; index < dataRows.Length; index++)
        {
            ConfigureRowProps(dataRows[index], repeatHeader: false);
            var session = index < saved.Length ? saved[index] : default;
            var rawDate = Text(session, "dateRange");
            var cleanDate = string.IsNullOrWhiteSpace(rawDate) ? "" : MultiWhitespace().Replace(rawDate.Trim(), " ");
            var cells = dataRows[index].Elements(Word + "tc").ToArray();
            if (cells.Length < 4)
                continue;

            for (var c = 0; c < 4; c++)
                SetCellWidth(cells[c], colWidths[c]);

            // Col 0: número en negrita 9pt + fecha compacta 8pt regular sin cortes bruscos
            SetSessionNumberCell(cells[0], $"{index + 1}", cleanDate);
            SetCellParagraphs(cells[1], Text(session, "title"), fontSizeHalfPt: 18, bold: false, center: false);
            SetCellParagraphs(cells[2], Text(session, "objective"), fontSizeHalfPt: 18, bold: false, center: false);
            SetCellParagraphs(cells[3], Text(session, "strategicActivities"), fontSizeHalfPt: 18, bold: false, center: false);
        }
    }

    private static void ConfigureRowProps(XElement row, bool repeatHeader)
    {
        var trPr = row.Element(Word + "trPr");
        if (trPr is null)
        {
            trPr = new XElement(Word + "trPr");
            row.AddFirst(trPr);
        }
        trPr.Elements(Word + "trHeight").Remove();
        trPr.Elements(Word + "cantSplit").Remove();
        trPr.Elements(Word + "tblHeader").Remove();
        trPr.AddFirst(new XElement(Word + "cantSplit"));
        if (repeatHeader)
            trPr.Add(new XElement(Word + "tblHeader"));
    }

    private static void SetCellWidth(XElement cell, int widthDxa)
    {
        var tcPr = cell.Element(Word + "tcPr");
        if (tcPr is null)
        {
            tcPr = new XElement(Word + "tcPr");
            cell.AddFirst(tcPr);
        }
        var tcW = tcPr.Element(Word + "tcW");
        if (tcW is null)
            tcPr.AddFirst(new XElement(Word + "tcW", new XAttribute(Word + "w", widthDxa), new XAttribute(Word + "type", "dxa")));
        else
        {
            tcW.SetAttributeValue(Word + "w", widthDxa);
            tcW.SetAttributeValue(Word + "type", "dxa");
        }
    }

    private static void SetSessionNumberCell(XElement cell, string number, string dateRange)
    {
        foreach (var p in cell.Elements(Word + "p").ToArray())
            p.Remove();

        var pNum = new XElement(Word + "p",
            new XElement(Word + "pPr",
                new XElement(Word + "spacing", new XAttribute(Word + "before", "20"), new XAttribute(Word + "after", "20")),
                new XElement(Word + "jc", new XAttribute(Word + "val", "center"))),
            BuildRun(number, fontSizeHalfPt: 18, bold: true));
        cell.Add(pNum);

        if (!string.IsNullOrWhiteSpace(dateRange))
        {
            var pDate = new XElement(Word + "p",
                new XElement(Word + "pPr",
                    new XElement(Word + "spacing", new XAttribute(Word + "before", "0"), new XAttribute(Word + "after", "20")),
                    new XElement(Word + "jc", new XAttribute(Word + "val", "center"))),
                BuildRun(dateRange, fontSizeHalfPt: 16, bold: false));
            cell.Add(pDate);
        }
    }

    private static void SetCellParagraphs(XElement cell, string text, int fontSizeHalfPt, bool bold, bool center)
    {
        foreach (var oldP in cell.Elements(Word + "p").ToArray())
            oldP.Remove();

        var pPr = new XElement(Word + "pPr",
            new XElement(Word + "spacing", new XAttribute(Word + "before", "20"), new XAttribute(Word + "after", "20"), new XAttribute(Word + "line", "220"), new XAttribute(Word + "lineRule", "auto")));
        if (center)
            pPr.Add(new XElement(Word + "jc", new XAttribute(Word + "val", "center")));

        var p = new XElement(Word + "p", pPr);
        if (!string.IsNullOrEmpty(text))
            p.Add(BuildRun(text, fontSizeHalfPt, bold));
        cell.Add(p);
    }

    private static void SetLabeledParagraph(XElement paragraph, params (string Text, bool Bold)[] segments)
    {
        foreach (var run in paragraph.Elements(Word + "r").ToArray())
            run.Remove();
        foreach (var (text, bold) in segments)
        {
            if (text.Length > 0)
                paragraph.Add(BuildRun(text, fontSizeHalfPt: 21, bold));
        }
    }

    private static void SetCleanParagraph(XElement paragraph, string text, int fontSizeHalfPt, bool bold)
    {
        foreach (var run in paragraph.Elements(Word + "r").ToArray())
            run.Remove();
        if (!string.IsNullOrEmpty(text))
            paragraph.Add(BuildRun(text, fontSizeHalfPt, bold));
    }

    private static XElement BuildRun(string text, int fontSizeHalfPt, bool bold)
    {
        // Orden estricto OOXML CT_RPr: rFonts -> b -> sz -> szCs
        var rPr = new XElement(Word + "rPr",
            new XElement(Word + "rFonts", new XAttribute(Word + "ascii", "Calibri"), new XAttribute(Word + "hAnsi", "Calibri")));
        if (bold)
            rPr.Add(new XElement(Word + "b"));
        rPr.Add(
            new XElement(Word + "sz", new XAttribute(Word + "val", fontSizeHalfPt)),
            new XElement(Word + "szCs", new XAttribute(Word + "val", fontSizeHalfPt)));

        var run = new XElement(Word + "r", rPr);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) run.Add(new XElement(Word + "br"));
            run.Add(new XElement(Word + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), lines[i]));
        }
        return run;
    }

    private static string Fallback(string primary, string fallback) =>
        !string.IsNullOrWhiteSpace(primary) ? primary.Trim() : fallback.Trim();

    private static string JoinNonEmpty(string separator, params string[] values) =>
        string.Join(separator, values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()));
}
