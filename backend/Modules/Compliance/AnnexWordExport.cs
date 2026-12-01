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
                    FillAcademicPerformance(body, task.FormPayload);
                    break;
                case "Anexo19AMensual":
                    FillMonthlyReport(archive, document, body, task);
                    break;
            }
            WriteXml(archive, DocumentPath, document);
        }

        return output.ToArray();
    }

    private static void FillTrajectory(ZipArchive archive, XDocument document, XElement body, DeliverableFormTask task)
    {
        var form = task.FormPayload;
        var tables = Tables(body);
        var main = TableRows(tables[0]);
        var second = TableRows(tables[1]);
        SetCell(main[3], 0, $"INSTITUTO TECNOLÓGICO DE: {Text(form, "instituteName")}");
        SetCell(main[5], 0, $"CARRERA: {Text(form, "career")}");
        SetCell(main[6], 0, $"Semestre: {Text(form, "semester")}");
        SetCell(main[7], 0, $"Evaluación parcial: {Text(form, "partialEvaluation")}");
        SetCell(main[8], 0, $"Mes: {Text(form, "monthLabel")}");
        SetCell(main[9], 0, $"Tutor: {Tutor(task)}");
        SetCell(main[10], 0, $"Grupo: {Text(form, "groupName")}\nAula: {Text(form, "classroom")}");

        var subjects = Rows(form, "subjects");
        for (var index = 0; index < Math.Min(subjects.Length, 6); index++)
            SetCell(main[6], index + 1, subjects[index].GetString() ?? "");

        var students = Rows(form, "students");
        FillRows(main.Skip(12).Concat(second.Take(5)).ToArray(), students, (row, student, number) =>
        {
            SetCell(row, 0, number.ToString());
            SetCell(row, 1, Text(student, "controlNumber"));
            SetCell(row, 2, Text(student, "studentName"));
            var incidences = Property(student, "incidencesBySubject");
            for (var subject = 0; subject < 6; subject++)
            {
                foreach (var code in Rows(incidences, subject.ToString()))
                    SetCell(row, 3 + subject * 7 + code.GetInt32() - 1, "X");
            }
        });
        SetCell(second[7], 0, Text(form, "observations"));
        var sessions = FindParagraph(body, "Escriba a continuación el número");
        SetText(sessions, $"Sesiones individuales: {NumberText(form, "individualSessions")}    Sesiones grupales: {NumberText(form, "groupSessions")}");
        SetText(FindParagraph(body, "Fecha:"), $"Fecha: {Text(form, "reportDate")}");
        var signature = FindParagraph(body, "Firma del tutor:");
        SetText(signature, $"Firma del tutor: {Tutor(task)}");
        SetText(FindParagraph(body, "Firma del Coordinador"),
            $"Firma del Coordinador de Tutoría del Departamento Académico: {Text(form, "coordinatorName")}");
        AddTutorSignature(archive, document, signature, form);
    }

    private static void FillAcademicPerformance(XElement body, JsonElement form)
    {
        var rows = TableRows(Tables(body)[0]);
        SetCell(rows[2], 0, $"SEMESTRE: {Text(form, "semester")}");
        var student = $"NOMBRE DEL ESTUDIANTE: {Text(form, "studentName")}";
        var control = Text(form, "studentControlNumber");
        if (control.Length > 0)
            student += $"    No. de control: {control}";
        SetCell(rows[3], 0, student);
        FillRows(rows.Skip(6).ToArray(), Rows(form, "subjects"), (row, subject, number) =>
        {
            SetCell(row, 0, $"{number}. {Text(subject, "subjectName")}");
            var topics = Rows(subject, "topics");
            for (var index = 0; index < Math.Min(topics.Length, 8); index++)
                SetCell(row, index + 1, topics[index].GetString() ?? "");
            SetCell(row, 9, Text(subject, "observations"));
        });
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
        if (coordinator.Length > 0 || departmentHead.Length > 0)
        {
            var labels = FindParagraph(body, "Nombre y firma del Coordinador");
            SetText(NextParagraph(labels), $"Coordinador de Tutoría: {coordinator}\nJefe de Departamento Académico: {departmentHead}");
        }
        var signature = FindParagraph(body, "Nombre y firma del tutor");
        SetText(signature, $"Nombre y firma del tutor: {Tutor(task)}");
        AddTutorSignature(archive, document, signature, form);
    }

    private static void AddTutorSignature(ZipArchive archive, XDocument document, XElement anchor, JsonElement form)
    {
        if (Property(form, "tutorSignatureConfirmed").ValueKind != JsonValueKind.True)
            return;

        var confirmation = new XElement(Word + "p");
        var image = new XElement(Word + "p");
        anchor.AddAfterSelf(confirmation, image);
        WriteSignature(archive, document, confirmation, image, form);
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
