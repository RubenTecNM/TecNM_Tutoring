using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;
using TecNM.Api.Modules.Compliance;
using static TecNM.Api.Modules.Metrics.FailureReportService;

namespace TecNM.Api.Modules.Metrics;

public sealed class FailureAnalyticsSource(TecNMDbContext tutoring, MetricsGroupScope groupScope)
{
    private const string Metrics = "Metrics";
    private const string MonthlyFollowUp = "MonthlyFollowUp";
    private const string FinalFollowUp = "FinalFollowUp";

    private sealed record Observation(string Teacher, short Month, string Group, string Code, string Name,
        int Enrolled, int Failed, string Risk, string Source, AcademicSubject? Subject)
    {
        public string GroupKey => string.Concat(Normalize(Group).Where(char.IsLetterOrDigit));
        public string SubjectKey => Normalize(Subject?.Key ?? (Code.Length > 0 ? Code : Name));
    }

    private sealed record SavedSheet(string Teacher, short Month, JsonElement? Data);
    private sealed record MonthlyRow(SavedSheet Sheet, string Group, string Code, string Name, int Enrolled, int Failed);
    internal sealed record ReferralCountEntry(short Month, string Area, long Count);

    internal static readonly (string Code, string Label)[] InstitutionalReferralAreas =
    [
        ("SP", "Servicios Psicológicos"),
        ("SS", "Servicio de Salud / Enfermería"),
        ("AA", "Asesoría Académica"),
        ("APAA", "Apoyo Académico / Tutorías"),
        ("AS", "Asistencia / Trabajo Social"),
        ("AD", "Actividades Deportivas"),
        ("BM", "Beca Manutención"),
        ("BT", "Beca Transporte"),
        ("BA", "Beca Alimenticia"),
    ];

    internal async Task<IReadOnlyList<ReferralCountEntry>> GetReferralsAsync(int periodId, short? month, DateOnly[] reportMonths,
        string? teacherKey, CancellationToken cancellationToken)
    {
        var campusZone = TimeZoneInfo.FindSystemTimeZoneById("America/Monterrey");
        int? startYear = reportMonths.Length == 0 ? null : reportMonths[0].Year;
        var yearByMonth = reportMonths.ToDictionary(date => date.Month, date => date.Year);
        int? CalendarYear(short reportingMonth) =>
            yearByMonth.TryGetValue(reportingMonth, out var year) ? year : startYear;

        var directQuery = tutoring.Referrals.AsNoTracking()
            .Where(item => item.PeriodId == periodId && !item.IsDeleted
                && (teacherKey == null || item.TutorKey == teacherKey));
        var directItems = await directQuery
            .Select(item => new { item.TutorKey, item.SupportArea, item.CreatedAt })
            .ToListAsync(cancellationToken);

        var direct = directItems
            .Select(item =>
            {
                var local = TimeZoneInfo.ConvertTime(item.CreatedAt, campusZone);
                return (Tutor: item.TutorKey, Year: local.Year, Month: (short)local.Month, Area: MapReferralArea(item.SupportArea));
            })
            .Where(item => CalendarYear(item.Month) is not { } year || item.Year == year)
            .ToList();

        var coveredTutorMonths = direct.Select(item =>
            (item.Tutor, Year: startYear is null ? (int?)null : item.Year, item.Month)).ToHashSet();
        var tutorsWithMonthly = direct.Select(item => item.Tutor).ToHashSet();

        var combined = direct
            .Where(item => month is null || item.Month == month)
            .GroupBy(item => (item.Month, item.Area))
            .Select(group => new ReferralCountEntry(group.Key.Month, group.Key.Area, group.LongCount()))
            .ToList();

        var deliverables = await tutoring.Deliverables.AsNoTracking()
            .Where(task => !task.IsDeleted && task.PeriodId == periodId
                && (task.Status == "OnTime" || task.Status == "Late")
                && (task.ReportType == "Anexo19AMensual"
                    || task.ReportType == FollowUpWorkbook.MonthlyReportType
                    || task.ReportType == FollowUpWorkbook.FinalReportType)
                && (teacherKey == null || task.TeacherKey == teacherKey))
            .OrderByDescending(task => task.UpdatedAt).ThenBy(task => task.Id)
            .Select(task => new { task.TeacherKey, task.ReportingMonth, task.ReportType, task.FormPayload })
            .ToListAsync(cancellationToken);

        var monthlyDeliverables = deliverables
            .Where(task => task.ReportType is "Anexo19AMensual" or FollowUpWorkbook.MonthlyReportType)
            .GroupBy(task => (task.TeacherKey, task.ReportingMonth));

        foreach (var group in monthlyDeliverables)
        {
            var coverageKey = (group.Key.TeacherKey, CalendarYear(group.Key.ReportingMonth), group.Key.ReportingMonth);
            if (coveredTutorMonths.Contains(coverageKey))
                continue;

            var standalone = group.FirstOrDefault(item => item.ReportType == "Anexo19AMensual");
            var entries = standalone is not null
                ? ReadReferralRows(Property(standalone.FormPayload, "students"))
                : [];
            if (entries.Count == 0 && group.FirstOrDefault(item => item.ReportType == FollowUpWorkbook.MonthlyReportType) is { } workbook)
                entries = ReadReferralRows(Property(Property(Property(workbook.FormPayload, "tabs"), "anexo_19a_mensual_tutor"), "rows"));

            if (entries.Count == 0)
                continue;

            tutorsWithMonthly.Add(group.Key.TeacherKey);
            if (month is null || group.Key.ReportingMonth == month)
                combined.AddRange(entries.Select(entry => new ReferralCountEntry(group.Key.ReportingMonth, entry.Area, entry.Count)));
        }

        foreach (var finalTask in deliverables.Where(task => task.ReportType == FollowUpWorkbook.FinalReportType)
                     .DistinctBy(task => task.TeacherKey))
        {
            if (tutorsWithMonthly.Contains(finalTask.TeacherKey))
                continue;

            var entries = ReadReferralRows(Property(Property(Property(finalTask.FormPayload, "tabs"), "anexo_19_reporte_semestral"), "rows"));
            if (entries.Count == 0)
                continue;

            tutorsWithMonthly.Add(finalTask.TeacherKey);
            if (month is null || finalTask.ReportingMonth == month)
                combined.AddRange(entries.Select(entry => new ReferralCountEntry(finalTask.ReportingMonth, entry.Area, entry.Count)));
        }

        return combined
            .GroupBy(item => (item.Month, item.Area))
            .Select(group => new ReferralCountEntry(group.Key.Month, group.Key.Area, group.Sum(item => item.Count)))
            .ToArray();
    }

    private static List<(string Area, long Count)> ReadReferralRows(JsonElement rows)
    {
        var list = new List<(string Area, long Count)>();
        if (rows.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var row in rows.EnumerateArray())
        {
            if (!int.TryParse(Text(row, "referredCount"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
                || count <= 0)
                continue;

            list.Add((MapReferralArea(Text(row, "referredArea")), count));
        }

        return list;
    }

    private static string MapReferralArea(string rawArea)
    {
        var norm = Normalize(rawArea);
        if (norm is "sp" or "psychology" or "psicologia" || norm.Contains("psicol", StringComparison.Ordinal))
            return "SP";
        if (norm is "ss" or "nursing" || norm.Contains("enfermer", StringComparison.Ordinal)
            || norm.Contains("salud", StringComparison.Ordinal) || norm.Contains("medic", StringComparison.Ordinal))
            return "SS";
        if (norm is "ad" or "sports" || norm.Contains("deport", StringComparison.Ordinal)
            || norm.Contains("adiccion", StringComparison.Ordinal))
            return "AD";
        if (norm is "bm" or "maintenancescholarship" || norm.Contains("manut", StringComparison.Ordinal))
            return "BM";
        if (norm is "bt" or "transportscholarship" || norm.Contains("transp", StringComparison.Ordinal))
            return "BT";
        if (norm is "ba" or "foodscholarship" || norm.Contains("aliment", StringComparison.Ordinal))
            return "BA";
        if (norm is "apaa" or "tutoring" or "performance" || norm.Contains("tutor", StringComparison.Ordinal)
            || norm.Contains("desempen", StringComparison.Ordinal))
            return "APAA";
        if (norm is "aa" or "academic" || norm.Contains("academ", StringComparison.Ordinal)
            || norm.Contains("asesor", StringComparison.Ordinal))
            return "AA";
        if (norm is "as" or "ts" or "socialwork" || norm.Contains("social", StringComparison.Ordinal)
            || norm.Contains("asist", StringComparison.Ordinal) || norm.Contains("socioecon", StringComparison.Ordinal)
            || norm.Contains("beca", StringComparison.Ordinal))
            return "AS";
        return "APAA";
    }

    public async Task<IReadOnlyList<MonthlyFailureMetric>> GetMonthlyAsync(FailureReportQuery query, short? month,
        string? teacherKey, CancellationToken cancellationToken)
    {
        var allowedGroups = await groupScope.ReadAsync(query.PeriodoId, teacherKey, cancellationToken);
        var reportsQuery = tutoring.FailureReports.AsNoTracking()
            .Where(report => !report.IsDeleted && report.PeriodId == query.PeriodoId && report.TotalStudents > 0
                && (month == null || report.ReportingMonth == month) && (teacherKey == null || report.TeacherKey == teacherKey));
        var reports = await MetricsGroupScope.Restrict(reportsQuery, allowedGroups)
            .Select(report => new { report.TeacherKey, report.ReportingMonth, report.Group, report.SubjectKey,
                report.TotalStudents, report.FailedStudents, report.RiskLevel })
            .ToListAsync(cancellationToken);

        var workbooks = tutoring.Deliverables.AsNoTracking()
            .Where(task => !task.IsDeleted && task.PeriodId == query.PeriodoId && (task.Status == "OnTime" || task.Status == "Late")
                && (month == null || task.ReportingMonth == month) && (teacherKey == null || task.TeacherKey == teacherKey))
            .OrderByDescending(task => task.UpdatedAt).ThenBy(task => task.Id);

        var monthlySheets = await workbooks.Where(task => task.ReportType == FollowUpWorkbook.MonthlyReportType)
            .Select(task => new SavedSheet(task.TeacherKey, task.ReportingMonth,
                task.FormPayload.GetProperty("tabs").GetProperty("seguimiento_ind_reprob")))
            .ToListAsync(cancellationToken);
        var finalSheets = await workbooks.Where(task => task.ReportType == FollowUpWorkbook.FinalReportType)
            .Select(task => new SavedSheet(task.TeacherKey, task.ReportingMonth,
                task.FormPayload.GetProperty("tabs").GetProperty("informe_final_tutores")))
            .ToListAsync(cancellationToken);

        var monthlyRows = monthlySheets.SelectMany(ReadMonthlyRows)
            .Where(row => MetricsGroupScope.Allows(allowedGroups, row.Group)).ToArray();
        var keys = reports.Select(report => report.SubjectKey).Concat(monthlyRows.Select(row => row.Code.ToUpperInvariant()))
            .Where(key => key.Length > 0).Distinct().ToArray();
        var subjects = await AcademicSubjectCatalog.ResolveAsync(tutoring, keys, cancellationToken);
        var subjectsByName = await ResolveNamesAsync(monthlyRows, cancellationToken);
        var direct = reports.Select(report =>
        {
            var subject = subjects.GetValueOrDefault(report.SubjectKey);
            return new Observation(report.TeacherKey, report.ReportingMonth, report.Group, report.SubjectKey,
                subject?.Name ?? "", report.TotalStudents, report.FailedStudents, report.RiskLevel, Metrics, subject);
        }).ToLookup(row => (row.Teacher, row.Month));

        var monthly = monthlyRows.Select(row =>
        {
            var subject = row.Code.Length == 0
                ? subjectsByName.GetValueOrDefault(Normalize(row.Name))
                : subjects.GetValueOrDefault(row.Code.ToUpperInvariant());
            return Create(row.Sheet, row.Group, row.Code, row.Name, row.Enrolled, row.Failed, MonthlyFollowUp, subject);
        });
        var selected = direct.SelectMany(rows => rows).ToList();
        foreach (var batch in monthly.GroupBy(row => (row.Teacher, row.Month)))
        {
            var accepted = new List<Observation>();
            foreach (var row in batch)
            {
                if (direct[batch.Key].Any(current => SameGroup(row, current)
                    && (row.SubjectKey == current.SubjectKey || row.Subject is null))
                    || accepted.Any(current => SameGroup(row, current) && row.SubjectKey == current.SubjectKey))
                    continue;

                accepted.Add(row);
            }

            selected.AddRange(accepted);
        }

        var byTutorMonth = selected.ToLookup(row => (row.Teacher, row.Month));
        var remainder = finalSheets.Select(ReadFinalRow).OfType<Observation>()
            .Where(row => MetricsGroupScope.Allows(allowedGroups, row.Group))
            .Where(row => !byTutorMonth[(row.Teacher, row.Month)].Any(current => SameGroup(row, current)))
            .DistinctBy(row => (row.Teacher, row.Month, row.GroupKey));
        selected.AddRange(remainder);

        var filtered = await ApplyFiltersAsync(selected, query, cancellationToken);
        return filtered.GroupBy(row => row.Month).OrderBy(group => group.Key).Select(group =>
        {
            var enrolled = group.Sum(row => (long)row.Enrolled);
            var failed = group.Sum(row => (long)row.Failed);
            return new MonthlyFailureMetric(group.Key, enrolled, failed,
                Math.Round(100m * failed / enrolled, 1, MidpointRounding.AwayFromZero),
                group.Select(row => row.Source).Distinct().ToArray());
        }).ToArray();
    }

    private async Task<Dictionary<string, AcademicSubject>> ResolveNamesAsync(MonthlyRow[] rows, CancellationToken cancellationToken)
    {
        var names = rows.Where(row => row.Code.Length == 0).Select(row => Normalize(row.Name)).ToHashSet();
        if (names.Count == 0)
            return [];

        var catalog = await tutoring.Subjects.AsNoTracking()
            .Where(subject => !subject.IsDeleted).ToListAsync(cancellationToken);
        return catalog.GroupBy(subject => Normalize(subject.Name))
            .Where(group => names.Contains(group.Key) && group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());
    }

    private async Task<IEnumerable<Observation>> ApplyFiltersAsync(List<Observation> rows, FailureReportQuery query,
        CancellationToken cancellationToken)
    {
        var filtered = rows.Where(row => query.RiskLevel is null || row.Risk == query.RiskLevel);
        var search = Normalize(query.Search ?? "");
        if (search.Length == 0)
            return filtered;

        var keys = filtered.Select(row => row.Teacher).Distinct().ToArray();
        var names = await tutoring.Users.AsNoTracking()
            .Where(user => user.DocenteClave != null && keys.Contains(user.DocenteClave))
            .Select(user => new { Key = user.DocenteClave!, user.Name })
            .ToDictionaryAsync(user => user.Key, user => user.Name, cancellationToken);
        return filtered.Where(row => Matches(row.Teacher) || Matches(names.GetValueOrDefault(row.Teacher))
            || Matches(row.Group) || Matches(row.Name) || Matches(row.Code) || Matches(row.Subject?.Key)
            || Matches(row.Subject?.OfficialCode) || Matches(row.Subject?.Name));

        bool Matches(string? value) => value is not null && Normalize(value).Contains(search, StringComparison.Ordinal);
    }

    private static bool SameGroup(Observation left, Observation right) =>
        left.GroupKey.Length == 0 || right.GroupKey.Length == 0 || left.GroupKey == right.GroupKey;

    private static Observation Create(SavedSheet sheet, string group, string code, string name, int enrolled, int failed,
        string source, AcademicSubject? subject = null) =>
        new(sheet.Teacher, sheet.Month, group, code, name, enrolled, failed,
            ClassifyRisk(Math.Round(100m * failed / enrolled, 2, MidpointRounding.AwayFromZero)), source, subject);

    private static IEnumerable<MonthlyRow> ReadMonthlyRows(SavedSheet sheet)
    {
        var data = sheet.Data.GetValueOrDefault();
        if (Property(data, "rows") is not { ValueKind: JsonValueKind.Array } rows)
            yield break;

        var group = Text(Property(data, "header"), "groupName");
        foreach (var row in rows.EnumerateArray())
        {
            var code = Text(row, "claveMateria");
            var name = Text(row, "subjectName");
            if ((code.Length > 0 || name.Length > 0)
                && TryCounts(row, "enrolled", "failed", out var enrolled, out var failed))
                yield return new(sheet, group, code, name, enrolled, failed);
        }
    }

    private static Observation? ReadFinalRow(SavedSheet sheet)
    {
        var data = sheet.Data.GetValueOrDefault();
        return TryCounts(data, "totalStudents", "failedCount", out var enrolled, out var failed)
            ? Create(sheet, Text(Property(data, "header"), "groupName"), "", "", enrolled, failed, FinalFollowUp)
            : null;
    }

    private static bool TryCounts(JsonElement row, string enrolledKey, string failedKey, out int enrolled, out int failed)
    {
        failed = 0;
        return int.TryParse(Text(row, enrolledKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out enrolled)
            && enrolled > 0
            && int.TryParse(Text(row, failedKey), NumberStyles.Integer, CultureInfo.InvariantCulture, out failed)
            && failed >= 0 && failed <= enrolled;
    }

    private static JsonElement Property(JsonElement row, string key) =>
        row.ValueKind == JsonValueKind.Object && row.TryGetProperty(key, out var value) ? value : default;

    private static string Text(JsonElement row, string key) => Property(row, key) is
        { ValueKind: JsonValueKind.Number or JsonValueKind.String } field ? field.ToString().Trim() : "";
}
