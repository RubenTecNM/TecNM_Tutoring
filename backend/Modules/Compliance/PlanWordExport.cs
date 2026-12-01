using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using static TecNM.Api.Modules.Compliance.OfficeTemplatePackage;
using static TecNM.Api.Modules.Compliance.WordTemplateDocument;

namespace TecNM.Api.Modules.Compliance;

public sealed class PlanWordExport(IWebHostEnvironment environment, IConfiguration configuration)
{
    private const string Template = "FORMATO PLAN DE TRABAJO TUTORIAS ene-junio-26.docx";
    private const string DocumentPath = "word/document.xml";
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
            SetText(FindParagraph(body, "Grupo:"), $"Grupo: {Text(form, "groupSemester")}    Periodo: {Text(form, "semesterLabel")}");
            SetText(FindParagraph(body, "Carrera:"), $"Carrera: {Text(form, "career")}");
            SetText(FindParagraph(body, "Turno:"), $"Turno: {Text(form, "shift")}");
            SetText(NextParagraph(FindParagraph(body, "Objetivo General del Curso:")), Text(form, "generalObjective"));
            FillSessions(body, Property(form, "sessions"));

            var monthly = FindParagraph(body, "Además de las actividades indicadas");
            var notes = Text(form, "monthlyActivitiesNotes");
            if (Property(form, "monthlyActivitiesConfirmed").ValueKind == JsonValueKind.True)
                notes = $"Actividades mensuales confirmadas.\n{notes}".TrimEnd();
            SetText(NextParagraph(monthly), notes);

            var tutor = FindParagraph(body, "TUTOR:");
            var name = Text(form, "tutorName");
            if (string.IsNullOrWhiteSpace(name))
                name = task.PrefilledData.GetValueOrDefault("docente_nombre", "");
            SetText(tutor, $"TUTOR: {name}");

            var confirmation = NextParagraph(tutor);
            WriteSignature(archive, document, confirmation, NextParagraph(confirmation), form);

            WriteXml(archive, DocumentPath, document);
        }
        return output.ToArray();
    }

    private static void FillSessions(XElement body, JsonElement sessions)
    {
        var saved = sessions.ValueKind == JsonValueKind.Array ? sessions.EnumerateArray().ToArray() : [];
        var rows = body.Element(Word + "tbl")!.Elements(Word + "tr").Skip(1).ToArray();
        for (var index = 0; index < rows.Length; index++)
        {
            var session = index < saved.Length ? saved[index] : default;
            var date = Text(session, "dateRange");
            var cells = rows[index].Elements(Word + "tc").ToArray();
            var values = new[] { date.Length == 0 ? $"{index + 1}" : $"{index + 1}\n{date}",
                Text(session, "title"), Text(session, "objective"), Text(session, "strategicActivities") };
            for (var column = 0; column < values.Length; column++)
            {
                var paragraphs = cells[column].Elements(Word + "p").ToArray();
                SetText(paragraphs[0], values[column]);
                foreach (var extra in paragraphs.Skip(1))
                    extra.Remove();
            }
        }
    }
}
