using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using static TecNM.Api.Modules.Compliance.OfficeTemplatePackage;
using static TecNM.Api.Modules.Compliance.WordTemplateDocument;

namespace TecNM.Api.Modules.Compliance;

public sealed class AnnexWordExport(IWebHostEnvironment environment, IConfiguration configuration)
{
    private const string DocumentPath = "word/document.xml";

    public async Task<byte[]?> ExportAsync(DeliverableFormTask task, CancellationToken cancellationToken)
    {
        var template = task.FormatKey switch
        {
            "Anexo14" => "Anexo 14.docx",
            "Anexo15" => "Anexo 15.docx",
            "Anexo19AMensual" => "Anexo 19-A.docx",
            _ => throw new ArgumentException("Formato de anexo inválido.")
        };
        using var output = await OpenAsync(environment, configuration, template, cancellationToken);
        if (output is null)
            return null;

        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            var document = ReadXml(archive, DocumentPath);
            var body = document.Root!.Element(Word + "body")!;
            switch (task.FormatKey)
            {
                case "Anexo14":
                    FillTrajectory(archive, document, body, task);
                    break;
                case "Anexo15":
                    FillAcademicPerformance(archive, document, body, task);
                    break;
                case "Anexo19AMensual":
                    FillMonthlyReport(archive, document, body, task);
                    break;
            }
            WriteXml(archive, DocumentPath, document);
        }

        return output.ToArray();
    }

    private static readonly string[] IncidenceLabelsFull =
    [
        "1. COMPETENCIA NO ALCANZADA",
        "2. INASISTENCIAS",
        "3. INDISCIPLINA",
        "4. NO ENTREGA TRAB/PRACT",
        "5. APOYO PSICOLÓGICO",
        "6. APOYO ECONÓMICO (BECA)",
        "7. OTRO"
    ];

    private static readonly string[] IncidenceLabelsCompact =
    [
        "1. Comp. no alc.",
        "2. Inasistencias",
        "3. Indisciplina",
        "4. No ent. trab.",
        "5. Apoyo psic.",
        "6. Apoyo econ.",
        "7. Otro"
    ];

    private static void FillTrajectory(ZipArchive archive, XDocument document, XElement body, DeliverableFormTask task)
    {
        var form = task.FormPayload;
        var sectPr = body.Element(Word + "sectPr");
        var subjectNames = Rows(form, "subjects")
            .Select((s, i) =>
            {
                var txt = s.ValueKind == JsonValueKind.String ? s.GetString()?.Trim() : "";
                return string.IsNullOrWhiteSpace(txt) ? $"ASIGNATURA {i + 1}" : txt;
            })
            .ToArray();
        if (subjectNames.Length == 0)
            subjectNames = ["ASIGNATURA 1"];

        var students = Rows(form, "students");
        var tutorName = Tutor(task);
        var coordinatorName = !string.IsNullOrWhiteSpace(Text(form, "coordinatorName"))
            ? Text(form, "coordinatorName")
            : (task.CoordinatorSignerName ?? "");

        // Preserva los párrafos institucionales del pie de la plantilla (INSTRUCCIONES DE LLENADO, NOTAS, Fecha, Firmas)
        var footerParagraphs = body.Elements(Word + "p")
            .SkipWhile(p => !string.Concat(p.Descendants(Word + "t").Select(t => t.Value))
                .Contains("INSTRUCCIONES DE LLENADO", StringComparison.OrdinalIgnoreCase))
            .Select(p => new XElement(p))
            .ToList();

        body.RemoveNodes();

        // Orientación horizontal con márgenes balanceados para N asignaturas sin compresión abrupta
        if (sectPr is not null)
        {
            var pgSz = sectPr.Element(Word + "pgSz");
            if (pgSz is null)
            {
                pgSz = new XElement(Word + "pgSz");
                sectPr.AddFirst(pgSz);
            }
            pgSz.SetAttributeValue(Word + "w", "15840");
            pgSz.SetAttributeValue(Word + "h", "12240");
            pgSz.SetAttributeValue(Word + "orient", "landscape");

            var pgMar = sectPr.Element(Word + "pgMar");
            if (pgMar is not null)
            {
                pgMar.SetAttributeValue(Word + "left", "540");
                pgMar.SetAttributeValue(Word + "right", "540");
                pgMar.SetAttributeValue(Word + "top", "540");
                pgMar.SetAttributeValue(Word + "bottom", "540");
            }
        }

        const int usableWidth = 14760; // 15840 - 540 - 540
        // Hasta 6 asignaturas caben en una sola tabla horizontal fiel a Anexo 14.docx (<= 46 cols).
        // Con > 6 asignaturas (7, 8, 9, 10+), se divide en bloques equilibrados de máximo 5 asignaturas
        // (siempre <= 39 cols, muy por debajo del límite de 63 cols de Word y con lectura cómoda).
        var maxSubjectsPerTable = subjectNames.Length <= 6
            ? subjectNames.Length
            : (int)Math.Ceiling(subjectNames.Length / Math.Ceiling(subjectNames.Length / 5.0));
        var subjectChunks = new List<(int StartIndex, string[] Names)>();
        for (var start = 0; start < subjectNames.Length; start += maxSubjectsPerTable)
        {
            var len = Math.Min(maxSubjectsPerTable, subjectNames.Length - start);
            subjectChunks.Add((start, subjectNames.Skip(start).Take(len).ToArray()));
        }

        for (var chunkIdx = 0; chunkIdx < subjectChunks.Count; chunkIdx++)
        {
            var (startSubjIdx, chunkSubjects) = subjectChunks[chunkIdx];
            var isLastChunk = chunkIdx == subjectChunks.Count - 1;
            if (chunkIdx > 0)
            {
                body.Add(
                    new XElement(Word + "p", new XElement(Word + "r", new XElement(Word + "br", new XAttribute(Word + "type", "page")))),
                    BuildStyledParagraph(
                        $"Continuación de asignaturas ({startSubjIdx + 1} a {startSubjIdx + chunkSubjects.Length} de {subjectNames.Length})",
                        bold: true, fontSizeHalfPt: 15));
            }

            body.Add(BuildAnexo14Table(
                form, tutorName, students, chunkSubjects, startSubjIdx,
                usableWidth, includeObservationsColumn: isLastChunk, includeGeneralObservations: isLastChunk));
        }

        if (subjectChunks.Any(c => c.Names.Length > 7))
        {
            body.Add(BuildStyledParagraph(
                "Leyenda de códigos de incidencia: 1. Competencia no alcanzada · 2. Inasistencias · 3. Indisciplina · 4. No entrega trab/pract · 5. Apoyo psicológico · 6. Apoyo económico (beca) · 7. Otro",
                fontSizeHalfPt: 13));
        }

        // Restaura y llena los párrafos oficiales del pie de página (INSTRUCCIONES DE LLENADO, NOTAS, Fecha y Firmas)
        if (footerParagraphs.Count > 0)
        {
            foreach (var p in footerParagraphs)
                body.Add(p);

            var sessionsP = footerParagraphs.FirstOrDefault(p =>
                string.Concat(p.Descendants(Word + "t").Select(t => t.Value))
                    .Contains("Sesiones", StringComparison.OrdinalIgnoreCase));
            if (sessionsP is not null)
            {
                SetText(sessionsP,
                    $"Escriba a continuación el número de sesiones individuales o grupales de Tutoría. Sesiones Individuales ({NumberText(form, "individualSessions")})     Sesiones grupales ({NumberText(form, "groupSessions")})");
            }

            var dateP = footerParagraphs.FirstOrDefault(p =>
                string.Concat(p.Descendants(Word + "t").Select(t => t.Value))
                    .StartsWith("Fecha", StringComparison.OrdinalIgnoreCase));
            if (dateP is not null)
                SetText(dateP, $"Fecha: {Text(form, "reportDate")}");

            var tutorP = footerParagraphs.FirstOrDefault(p =>
                string.Concat(p.Descendants(Word + "t").Select(t => t.Value))
                    .StartsWith("Firma del tutor", StringComparison.OrdinalIgnoreCase));
            if (tutorP is not null)
            {
                SetText(tutorP, $"Firma del tutor: {tutorName}");
                AddTutorSignature(archive, document, tutorP, form, task.TutorDigitalSignatureDataUrl);
            }

            var coordP = footerParagraphs.FirstOrDefault(p =>
                string.Concat(p.Descendants(Word + "t").Select(t => t.Value))
                    .StartsWith("Firma del Coordinador", StringComparison.OrdinalIgnoreCase));
            if (coordP is not null)
            {
                SetText(coordP, $"Firma del Coordinador de Tutoría del Departamento Académico: {coordinatorName}");
                if (task.CoordinatorSignedAt is not null)
                    WriteCoordinatorSignature(archive, document, coordP, task.CoordinatorSignerName, task.CoordinatorDigitalSignatureDataUrl);
            }
        }
        else
        {
            var tutorParagraph = BuildStyledParagraph($"Firma del tutor: {tutorName}", bold: true, fontSizeHalfPt: 16);
            var coordParagraph = BuildStyledParagraph($"Firma del Coordinador de Tutoría del Departamento Académico: {coordinatorName}", bold: true, fontSizeHalfPt: 16);
            body.Add(
                BuildStyledParagraph($"Sesiones Individuales ({NumberText(form, "individualSessions")})     Sesiones grupales ({NumberText(form, "groupSessions")})", bold: true, fontSizeHalfPt: 16),
                BuildStyledParagraph($"Fecha: {Text(form, "reportDate")}", fontSizeHalfPt: 16),
                tutorParagraph,
                coordParagraph);
            AddTutorSignature(archive, document, tutorParagraph, form, task.TutorDigitalSignatureDataUrl);
            if (task.CoordinatorSignedAt is not null)
                WriteCoordinatorSignature(archive, document, coordParagraph, task.CoordinatorSignerName, task.CoordinatorDigitalSignatureDataUrl);
        }

        if (sectPr is not null)
            body.Add(sectPr);
    }

    private static XElement BuildAnexo14Table(
        JsonElement form, string tutorName, JsonElement[] students, string[] chunkSubjects, int startSubjIdx,
        int usableWidth, bool includeObservationsColumn, bool includeGeneralObservations)
    {
        var totalCols = 3 + chunkSubjects.Length * 7 + (includeObservationsColumn ? 1 : 0);

        var noW = 340;
        var ctrlW = 1040;
        var nameW = chunkSubjects.Length >= 7 ? 2150 : 2400;
        var obsW = includeObservationsColumn ? (chunkSubjects.Length >= 7 ? 1650 : 1900) : 0;
        var subPool = Math.Max(2100, usableWidth - noW - ctrlW - nameW - obsW);
        var subColW = Math.Max(140, subPool / (chunkSubjects.Length * 7));
        var actualSubPool = subColW * chunkSubjects.Length * 7;
        var remainder = Math.Max(0, usableWidth - (noW + ctrlW + nameW + actualSubPool + obsW));
        if (includeObservationsColumn)
            obsW += remainder;
        else
            nameW += remainder;

        var colWidths = new List<int>(totalCols) { noW, ctrlW, nameW };
        for (var i = 0; i < chunkSubjects.Length * 7; i++)
            colWidths.Add(subColW);
        if (includeObservationsColumn)
            colWidths.Add(obsW);

        var tbl = new XElement(Word + "tbl",
            new XElement(Word + "tblPr",
                new XElement(Word + "tblStyle", new XAttribute(Word + "val", "TableNormal")),
                new XElement(Word + "tblW", new XAttribute(Word + "w", colWidths.Sum()), new XAttribute(Word + "type", "dxa")),
                new XElement(Word + "tblBorders",
                    new XElement(Word + "top", new XAttribute(Word + "val", "single"), new XAttribute(Word + "sz", "4"), new XAttribute(Word + "space", "0"), new XAttribute(Word + "color", "000000")),
                    new XElement(Word + "left", new XAttribute(Word + "val", "single"), new XAttribute(Word + "sz", "4"), new XAttribute(Word + "space", "0"), new XAttribute(Word + "color", "000000")),
                    new XElement(Word + "bottom", new XAttribute(Word + "val", "single"), new XAttribute(Word + "sz", "4"), new XAttribute(Word + "space", "0"), new XAttribute(Word + "color", "000000")),
                    new XElement(Word + "right", new XAttribute(Word + "val", "single"), new XAttribute(Word + "sz", "4"), new XAttribute(Word + "space", "0"), new XAttribute(Word + "color", "000000")),
                    new XElement(Word + "insideH", new XAttribute(Word + "val", "single"), new XAttribute(Word + "sz", "4"), new XAttribute(Word + "space", "0"), new XAttribute(Word + "color", "000000")),
                    new XElement(Word + "insideV", new XAttribute(Word + "val", "single"), new XAttribute(Word + "sz", "4"), new XAttribute(Word + "space", "0"), new XAttribute(Word + "color", "000000"))),
                new XElement(Word + "tblLayout", new XAttribute(Word + "type", "fixed")),
                new XElement(Word + "tblCellMar",
                    new XElement(Word + "top", new XAttribute(Word + "w", "30"), new XAttribute(Word + "type", "dxa")),
                    new XElement(Word + "left", new XAttribute(Word + "w", "24"), new XAttribute(Word + "type", "dxa")),
                    new XElement(Word + "bottom", new XAttribute(Word + "w", "30"), new XAttribute(Word + "type", "dxa")),
                    new XElement(Word + "right", new XAttribute(Word + "w", "24"), new XAttribute(Word + "type", "dxa")))),
            new XElement(Word + "tblGrid", colWidths.Select(w => new XElement(Word + "gridCol", new XAttribute(Word + "w", w)))));

        var fullW = colWidths.Sum();
        var leftBlockW = noW + ctrlW + nameW;
        var subjBlockW = subColW * 7;

        // Filas 0..3: Encabezado oficial TecNM (con tblHeader contiguo desde la fila 0 para repetir en cada página)
        tbl.Add(
            BuildBannerRow("ANEXO 14", fullW, totalCols, bold: true, fontSizeHalfPt: 20, center: true, shadeHex: "E2E8F0", repeatHeader: true),
            BuildBannerRow("FORMATO DE SEGUIMIENTO DE LA TRAYECTORIA ACADÉMICA", fullW, totalCols, bold: true, fontSizeHalfPt: 18, center: true, shadeHex: "F1F5F9", repeatHeader: true),
            BuildBannerRow("PROGRAMA INSTITUCIONAL DE TUTORÍA", fullW, totalCols, bold: true, fontSizeHalfPt: 17, center: true, shadeHex: "F8FAFC", repeatHeader: true),
            BuildBannerRow($"INSTITUTO TECNOLÓGICO DE: {Text(form, "instituteName")}", fullW, totalCols, bold: true, fontSizeHalfPt: 16, center: false, repeatHeader: true));

        // Fila 4: CARRERA + N ASIGNATURAS (vMerge=restart) + OBSERVACIONES INDIVIDUALES (si aplica)
        var subjFontSize = chunkSubjects.Length >= 7 ? 13 : 14;
        var row4 = new XElement(Word + "tr", new XElement(Word + "trPr", new XElement(Word + "cantSplit"), new XElement(Word + "tblHeader")));
        row4.Add(BuildCell($"CARRERA: {Text(form, "career")}", leftBlockW, bold: true, fontSizeHalfPt: 15, gridSpan: 3));
        foreach (var subj in chunkSubjects)
            row4.Add(BuildCell(subj, subjBlockW, bold: true, fontSizeHalfPt: subjFontSize, center: true, gridSpan: 7, vMerge: "restart", shadeHex: "EBF3FF"));
        if (includeObservationsColumn)
            row4.Add(BuildCell("OBSERVACIONES INDIVIDUALES", obsW, bold: true, fontSizeHalfPt: 13, center: true, vMerge: "restart", shadeHex: "EBF3FF"));
        tbl.Add(row4);

        // Fila 5: Semestre + continuación vertical de asignaturas y observaciones
        var row5 = new XElement(Word + "tr", new XElement(Word + "trPr", new XElement(Word + "cantSplit"), new XElement(Word + "tblHeader")));
        row5.Add(BuildCell($"Semestre: {Text(form, "semester")}", leftBlockW, bold: true, fontSizeHalfPt: 15, gridSpan: 3));
        for (var i = 0; i < chunkSubjects.Length; i++)
            row5.Add(BuildCell("", subjBlockW, fontSizeHalfPt: 12, gridSpan: 7, vMerge: "continue", shadeHex: "EBF3FF"));
        if (includeObservationsColumn)
            row5.Add(BuildCell("", obsW, fontSizeHalfPt: 12, vMerge: "continue", shadeHex: "EBF3FF"));
        tbl.Add(row5);

        // Filas 6..9: Bloque izquierdo de datos generales + 7 subcolumnas verticales por asignatura
        var incidenceLabels = chunkSubjects.Length > 7 ? IncidenceLabelsCompact : IncidenceLabelsFull;
        var incFontSize = chunkSubjects.Length > 7 ? 10 : 11;
        string[] leftMetaRows =
        [
            $"Evaluación parcial: (Nivel de desempeño) {Text(form, "partialEvaluation")}",
            $"Mes: {Text(form, "monthLabel")}",
            $"Tutor: {tutorName}",
            $"Grupo: {Text(form, "groupName")}    Aula: {Text(form, "classroom")}"
        ];

        for (var r = 0; r < leftMetaRows.Length; r++)
        {
            var metaRow = new XElement(Word + "tr", new XElement(Word + "trPr", new XElement(Word + "cantSplit"), new XElement(Word + "tblHeader")));
            metaRow.Add(BuildCell(leftMetaRows[r], leftBlockW, bold: true, fontSizeHalfPt: 14, gridSpan: 3));
            for (var s = 0; s < chunkSubjects.Length; s++)
            {
                for (var c = 0; c < 7; c++)
                {
                    if (r == 0)
                        metaRow.Add(BuildCell(incidenceLabels[c], subColW, bold: false, fontSizeHalfPt: incFontSize, vMerge: "restart", verticalText: true, shadeHex: "F8FAFC"));
                    else
                        metaRow.Add(BuildCell("", subColW, fontSizeHalfPt: incFontSize, vMerge: "continue", shadeHex: "F8FAFC"));
                }
            }
            if (includeObservationsColumn)
                metaRow.Add(BuildCell("", obsW, fontSizeHalfPt: 12, vMerge: "continue", shadeHex: "EBF3FF"));
            tbl.Add(metaRow);
        }

        // Fila 10: Encabezado de columnas de estudiante
        var stuHeaderRow = new XElement(Word + "tr", new XElement(Word + "trPr", new XElement(Word + "cantSplit"), new XElement(Word + "tblHeader")));
        stuHeaderRow.Add(
            BuildCell("No.", noW, bold: true, fontSizeHalfPt: 13, center: true, shadeHex: "F1F5F9"),
            BuildCell("No. de Control", ctrlW, bold: true, fontSizeHalfPt: 13, center: true, shadeHex: "F1F5F9"),
            BuildCell("Nombre del estudiante", nameW, bold: true, fontSizeHalfPt: 13, center: true, shadeHex: "F1F5F9"));
        for (var i = 0; i < chunkSubjects.Length * 7; i++)
            stuHeaderRow.Add(BuildCell("", subColW, fontSizeHalfPt: incFontSize, vMerge: "continue", shadeHex: "F8FAFC"));
        if (includeObservationsColumn)
            stuHeaderRow.Add(BuildCell("", obsW, fontSizeHalfPt: 12, vMerge: "continue", shadeHex: "EBF3FF"));
        tbl.Add(stuHeaderRow);

        // Filas de estudiantes (mínimo 15 filas para conservar presentación institucional)
        var rowCount = Math.Max(students.Length, 15);
        for (var idx = 0; idx < rowCount; idx++)
        {
            var rowEl = new XElement(Word + "tr", new XElement(Word + "trPr", new XElement(Word + "cantSplit")));
            if (idx < students.Length)
            {
                var student = students[idx];
                var incidences = Property(student, "incidencesBySubject");
                rowEl.Add(
                    BuildCell((idx + 1).ToString(), noW, fontSizeHalfPt: 13, center: true),
                    BuildCell(Text(student, "controlNumber"), ctrlW, fontSizeHalfPt: 13, center: true),
                    BuildCell(Text(student, "studentName"), nameW, fontSizeHalfPt: 13));
                for (var s = 0; s < chunkSubjects.Length; s++)
                {
                    var globalSubjIdx = startSubjIdx + s;
                    var marked = Rows(incidences, globalSubjIdx.ToString())
                        .Where(c => c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out _))
                        .Select(c => c.GetInt32())
                        .ToHashSet();
                    for (var code = 1; code <= 7; code++)
                        rowEl.Add(BuildCell(marked.Contains(code) ? "X" : "", subColW, bold: true, fontSizeHalfPt: 13, center: true));
                }
                if (includeObservationsColumn)
                    rowEl.Add(BuildCell(Text(student, "observations"), obsW, fontSizeHalfPt: 13));
            }
            else
            {
                rowEl.Add(
                    BuildCell((idx + 1).ToString(), noW, fontSizeHalfPt: 13, center: true),
                    BuildCell("", ctrlW, fontSizeHalfPt: 13),
                    BuildCell("", nameW, fontSizeHalfPt: 13));
                for (var i = 0; i < chunkSubjects.Length * 7; i++)
                    rowEl.Add(BuildCell("", subColW, fontSizeHalfPt: 13, center: true));
                if (includeObservationsColumn)
                    rowEl.Add(BuildCell("", obsW, fontSizeHalfPt: 13));
            }
            tbl.Add(rowEl);
        }

        // Bloque OBSERVACIONES generales integrado al final de la última tabla (fiel a Anexo 14.docx)
        if (includeGeneralObservations)
        {
            tbl.Add(
                BuildBannerRow("OBSERVACIONES (Descripción de la sesión, eventos y estrategia utilizada)", fullW, totalCols, bold: true, fontSizeHalfPt: 15, center: false, shadeHex: "F1F5F9"),
                BuildBannerRow(Text(form, "observations"), fullW, totalCols, bold: false, fontSizeHalfPt: 15, center: false));
        }

        return tbl;
    }

    private static XElement BuildBannerRow(
        string text, int widthDxa, int gridSpan, bool bold, int fontSizeHalfPt, bool center,
        string? shadeHex = null, bool repeatHeader = false)
    {
        var trPr = new XElement(Word + "trPr", new XElement(Word + "cantSplit"));
        if (repeatHeader)
            trPr.Add(new XElement(Word + "tblHeader"));
        return new XElement(Word + "tr",
            trPr,
            BuildCell(text, widthDxa, bold: bold, fontSizeHalfPt: fontSizeHalfPt, center: center, gridSpan: gridSpan, shadeHex: shadeHex));
    }

    private static XElement BuildStyledParagraph(string text, bool bold = false, int fontSizeHalfPt = 16, bool center = false)
    {
        // Orden estricto OOXML CT_RPr: rFonts -> b -> sz -> szCs
        var rPr = new XElement(Word + "rPr",
            new XElement(Word + "rFonts", new XAttribute(Word + "ascii", "Calibri"), new XAttribute(Word + "hAnsi", "Calibri")));
        if (bold) rPr.Add(new XElement(Word + "b"));
        rPr.Add(
            new XElement(Word + "sz", new XAttribute(Word + "val", fontSizeHalfPt)),
            new XElement(Word + "szCs", new XAttribute(Word + "val", fontSizeHalfPt)));

        var pPr = new XElement(Word + "pPr",
            new XElement(Word + "spacing", new XAttribute(Word + "before", "20"), new XAttribute(Word + "after", "20")));
        if (center) pPr.Add(new XElement(Word + "jc", new XAttribute(Word + "val", "center")));
        return new XElement(Word + "p", pPr,
            new XElement(Word + "r", rPr, new XElement(Word + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
    }

    private static XElement BuildCell(
        string text, int widthDxa, bool bold = false, int fontSizeHalfPt = 14, bool center = false,
        int gridSpan = 1, string? vMerge = null, bool verticalText = false, string? shadeHex = null)
    {
        // Orden estricto OOXML CT_TcPrInner: tcW -> gridSpan -> vMerge -> shd -> textDirection -> vAlign
        var tcPr = new XElement(Word + "tcPr",
            new XElement(Word + "tcW", new XAttribute(Word + "w", widthDxa), new XAttribute(Word + "type", "dxa")));
        if (gridSpan > 1)
            tcPr.Add(new XElement(Word + "gridSpan", new XAttribute(Word + "val", gridSpan)));
        if (vMerge == "restart")
            tcPr.Add(new XElement(Word + "vMerge", new XAttribute(Word + "val", "restart")));
        else if (vMerge == "continue")
            tcPr.Add(new XElement(Word + "vMerge"));
        if (!string.IsNullOrWhiteSpace(shadeHex))
            tcPr.Add(new XElement(Word + "shd", new XAttribute(Word + "val", "clear"), new XAttribute(Word + "color", "auto"), new XAttribute(Word + "fill", shadeHex)));
        if (verticalText)
            tcPr.Add(new XElement(Word + "textDirection", new XAttribute(Word + "val", "btLr")));
        tcPr.Add(new XElement(Word + "vAlign", new XAttribute(Word + "val", "center")));
        return new XElement(Word + "tc", tcPr, BuildStyledParagraph(text, bold, fontSizeHalfPt, center));
    }

    private static void FillAcademicPerformance(ZipArchive archive, XDocument document, XElement body, DeliverableFormTask task)
    {
        var form = task.FormPayload;
        var table = Tables(body)[0];
        var rows = TableRows(table);

        // Marca filas de encabezado 0..5 como tblHeader contiguo y cantSplit para paginación limpia con > 7 asignaturas
        for (var h = 0; h < Math.Min(6, rows.Length); h++)
            EnsureRowProps(rows[h], repeatHeader: true);

        var semester = Text(form, "semester");
        if (string.IsNullOrWhiteSpace(semester))
            semester = task.PrefilledData.GetValueOrDefault("semestre", "");
        var career = task.PrefilledData.GetValueOrDefault("carrera", "");
        var group = task.PrefilledData.GetValueOrDefault("grupo", "");
        var period = task.PrefilledData.GetValueOrDefault("periodo", "");

        var semParts = new List<string> { $"SEMESTRE: {semester}" };
        if (!string.IsNullOrWhiteSpace(career)) semParts.Add($"CARRERA: {career}");
        if (!string.IsNullOrWhiteSpace(group)) semParts.Add($"GRUPO: {group}");
        SetCellRelaxed(rows[2], 0, string.Join("    |    ", semParts));

        var studentName = Text(form, "studentName");
        if (string.IsNullOrWhiteSpace(studentName))
            studentName = task.PrefilledData.GetValueOrDefault("alumno_nombre", "");
        var control = Text(form, "studentControlNumber");
        if (string.IsNullOrWhiteSpace(control))
            control = task.PrefilledData.GetValueOrDefault("matricula", "");
        var studentLine = $"NOMBRE DEL ESTUDIANTE: {studentName}";
        if (!string.IsNullOrWhiteSpace(control))
            studentLine += $"    No. de control: {control}";
        SetCellRelaxed(rows[3], 0, studentLine);

        var savedSubjects = Rows(form, "subjects");
        var subjectRows = savedSubjects.Length > 0
            ? savedSubjects.Select(s => (
                Name: Text(s, "subjectName"),
                Topics: Rows(s, "topics").Select(t => t.ValueKind == JsonValueKind.String ? t.GetString() ?? "" : t.ToString()).ToArray(),
                Observations: Text(s, "observations")))
                .ToArray()
            : (task.GroupSubjects ?? [])
                .Select(s => (Name: s.SubjectName, Topics: Array.Empty<string>(), Observations: ""))
                .ToArray();

        var templateDataRows = rows.Skip(6).ToArray();
        var lastRow = templateDataRows[^1];
        var blankTemplate = new XElement(lastRow);

        var totalRows = Math.Max(subjectRows.Length, templateDataRows.Length);
        for (var i = 0; i < totalRows; i++)
        {
            XElement targetRow;
            if (i < templateDataRows.Length)
            {
                targetRow = templateDataRows[i];
            }
            else
            {
                targetRow = new XElement(blankTemplate);
                lastRow.AddAfterSelf(targetRow);
                lastRow = targetRow;
            }
            EnsureRowProps(targetRow, repeatHeader: false);

            if (i < subjectRows.Length)
            {
                var subj = subjectRows[i];
                SetCellRelaxed(targetRow, 0, $"{i + 1}. {subj.Name}");
                for (var t = 0; t < 8; t++)
                {
                    var gradeText = t < subj.Topics.Length ? subj.Topics[t].Trim() : "";
                    var isFailing = decimal.TryParse(gradeText, System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out var num) && num >= 0 && num < 70;
                    SetCellRelaxed(targetRow, t + 1, gradeText, colorHex: isFailing ? "DC2626" : null);
                }
                SetCellRelaxed(targetRow, 9, subj.Observations);
            }
            else
            {
                SetCellRelaxed(targetRow, 0, $"{i + 1}.");
                for (var c = 1; c <= 9; c++)
                    SetCellRelaxed(targetRow, c, "");
            }
        }

        // Contexto del tutor/periodo y firmas digitales al pie (preservando instrucciones y sectPr de Anexo 15.docx)
        var sectPr = body.Element(Word + "sectPr");
        var metaText = $"Tutor: {Tutor(task)}"
            + (!string.IsNullOrWhiteSpace(period) ? $"    |    Periodo: {period}" : "")
            + (task.ReportingMonth > 0 ? $"    |    Mes: {task.ReportingMonth:00}" : "");
        var metaParagraph = BuildStyledParagraph(metaText, bold: true, fontSizeHalfPt: 18);
        if (sectPr is not null)
            sectPr.AddBeforeSelf(metaParagraph);
        else
            body.Add(metaParagraph);

        if (task.CoordinatorSignedAt is not null)
            WriteCoordinatorSignature(archive, document, metaParagraph, task.CoordinatorSignerName, task.CoordinatorDigitalSignatureDataUrl);
    }

    private static void EnsureRowProps(XElement row, bool repeatHeader)
    {
        var trPr = row.Element(Word + "trPr");
        if (trPr is null)
        {
            trPr = new XElement(Word + "trPr");
            row.AddFirst(trPr);
        }
        // Quita altura fija exacta que recorta texto largo
        trPr.Elements(Word + "trHeight").Remove();
        if (trPr.Element(Word + "cantSplit") is null)
            trPr.AddFirst(new XElement(Word + "cantSplit"));
        if (repeatHeader && trPr.Element(Word + "tblHeader") is null)
            trPr.Add(new XElement(Word + "tblHeader"));
    }

    private static void SetCellRelaxed(XElement row, int index, string value, string? colorHex = null)
    {
        var cell = row.Elements(Word + "tc").ElementAt(index);
        var paragraphs = cell.Elements(Word + "p").ToArray();
        var p = paragraphs[0];
        var spacing = p.Element(Word + "pPr")?.Element(Word + "spacing");
        if (spacing is not null && (string?)spacing.Attribute(Word + "lineRule") == "exact")
            spacing.SetAttributeValue(Word + "lineRule", "auto");

        SetText(p, value);
        if (!string.IsNullOrWhiteSpace(colorHex))
        {
            foreach (var r in p.Elements(Word + "r"))
            {
                var rPr = r.Element(Word + "rPr");
                if (rPr is null)
                {
                    rPr = new XElement(Word + "rPr");
                    r.AddFirst(rPr);
                }
                rPr.Elements(Word + "color").Remove();
                var szNode = rPr.Element(Word + "sz") ?? rPr.Element(Word + "szCs");
                var colorEl = new XElement(Word + "color", new XAttribute(Word + "val", colorHex));
                if (szNode is not null)
                    szNode.AddBeforeSelf(colorEl);
                else
                    rPr.Add(colorEl);
            }
        }
        foreach (var extra in paragraphs.Skip(1))
            extra.Remove();
    }

    private static void FillMonthlyReport(ZipArchive archive, XDocument document, XElement body, DeliverableFormTask task)
    {
        var form = task.FormPayload;
        var tables = Tables(body);
        var main = TableRows(tables[0]);
        var second = TableRows(tables[1]);
        SetCell(main[1], 0, $"Instituto Tecnológico: {Text(form, "instituteName")}");
        SetCell(main[2], 0, $"Nombre del Tutor: {Tutor(task)}");
        SetCell(main[2], 1, $"Fecha: {Text(form, "reportDate")}");
        SetCell(main[3], 0, $"Programa educativo: {Text(form, "educationalProgram")}");
        SetCell(main[3], 1, $"Grupo: {Text(form, "groupName")}");
        SetCell(main[3], 2, $"Hora: {Text(form, "scheduleHour")}");
        FillRows(main.Skip(6).Concat(second.Take(5)).ToArray(), Rows(form, "students"), (row, student, number) =>
        {
            SetCell(row, 0, $"{number}. {Text(student, "studentName")}");
            SetCell(row, 1, Text(student, "groupTutoringCount"));
            SetCell(row, 2, Text(student, "individualTutoringCount"));
            SetCell(row, 3, Text(student, "referredCount"));
            SetCell(row, 4, Text(student, "referredArea"));
        });
        SetCell(second[6], 0, $"Observaciones: {Text(form, "observations")}");
        SetText(FindParagraph(body, "Fecha de entrega"), $"Fecha de entrega de este reporte: {Text(form, "deliveryDate")}");
        var coordinator = Text(form, "coordinatorName");
        var departmentHead = Text(form, "departmentHeadName");
        var labels = FindParagraph(body, "Nombre y firma del Coordinador");
        if (coordinator.Length > 0 || departmentHead.Length > 0)
        {
            SetText(NextParagraph(labels), $"Coordinador de Tutoría: {coordinator}\nJefe de Departamento Académico: {departmentHead}");
        }
        var signature = FindParagraph(body, "Nombre y firma del tutor");
        SetText(signature, $"Nombre y firma del tutor: {Tutor(task)}");
        AddTutorSignature(archive, document, signature, form, task.TutorDigitalSignatureDataUrl);
        if (task.CoordinatorSignedAt is not null)
            WriteCoordinatorSignature(archive, document, NextParagraph(labels), task.CoordinatorSignerName, task.CoordinatorDigitalSignatureDataUrl);
    }

    private static void AddTutorSignature(ZipArchive archive, XDocument document, XElement anchor, JsonElement form, string? fallbackDataUrl)
    {
        if (Property(form, "tutorSignatureConfirmed").ValueKind != JsonValueKind.True)
            return;

        var confirmation = new XElement(Word + "p");
        var image = new XElement(Word + "p");
        anchor.AddAfterSelf(confirmation, image);
        WriteSignature(archive, document, confirmation, image, form, fallbackDataUrl);
        if (!image.HasElements)
            image.Remove();
    }

    private static string Tutor(DeliverableFormTask task)
    {
        var name = Text(task.FormPayload, "tutorName");
        return string.IsNullOrWhiteSpace(name) ? task.PrefilledData.GetValueOrDefault("docente_nombre", "") : name;
    }

    private static XElement[] Tables(XElement body) => body.Elements(Word + "tbl").ToArray();

    private static XElement[] TableRows(XElement table) => table.Elements(Word + "tr").ToArray();

    private static void FillRows(XElement[] rows, JsonElement[] values, Action<XElement, JsonElement, int> fill)
    {
        var last = rows[^1];
        var blank = new XElement(last);
        for (var index = 0; index < values.Length; index++)
        {
            if (index < rows.Length)
            {
                fill(rows[index], values[index], index + 1);
                continue;
            }

            var extra = new XElement(blank);
            last.AddAfterSelf(extra);
            fill(extra, values[index], index + 1);
            last = extra;
        }
    }

    private static void SetCell(XElement row, int index, string value)
    {
        var cell = row.Elements(Word + "tc").ElementAt(index);
        var paragraphs = cell.Elements(Word + "p").ToArray();
        SetText(paragraphs[0], value);
        foreach (var paragraph in paragraphs.Skip(1))
            paragraph.Remove();
    }
}
