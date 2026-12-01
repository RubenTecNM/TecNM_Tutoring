using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Metrics;

public sealed class FailureReportService(TecNMDbContext tutoring, MainDbContext main)
{
    private const decimal InterventionThreshold = 30;

    public async Task<FailureReportPage?> ListAsync(FailureReportQuery query, string? teacherKey,
        CancellationToken cancellationToken)
    {
        var offset = (query.Page - 1L) * query.Limit;
        if (query.PeriodoId < 1 || query.Page < 1 || query.Limit is < 1 or > 100 || offset > int.MaxValue
            || query.Month is < 1 or > 12 || query.Search?.Length > 160
            || query.RiskLevel is not (null or "Low" or "Medium" or "High" or "Critical"))
            return null;

        var filtered = tutoring.FailureReports.AsNoTracking()
            .Where(report => !report.IsDeleted && report.PeriodId == query.PeriodoId);
        if (teacherKey is not null)
            filtered = filtered.Where(report => report.TeacherKey == teacherKey);
        if (query.Month is { } month)
            filtered = filtered.Where(report => report.ReportingMonth == month);
        if (query.RiskLevel is { } risk)
            filtered = filtered.Where(report => report.RiskLevel == risk);
        if (!string.IsNullOrWhiteSpace(query.Search))
            filtered = await FilterSearchAsync(filtered, query.Search, cancellationToken);

        var counters = await filtered.GroupBy(_ => 1).Select(group => new
        {
            Total = group.Count(),
            Intervention = group.Count(report => report.FailurePercentage > InterventionThreshold),
            Critical = group.Count(report => report.RiskLevel == "Critical"),
            Average = group.Average(report => report.FailurePercentage)
        }).SingleOrDefaultAsync(cancellationToken);

        var reports = await filtered.OrderByDescending(report => report.CreatedAt).ThenBy(report => report.Id)
            .Skip((int)offset).Take(query.Limit).ToListAsync(cancellationToken);
        return new FailureReportPage(await ToResponsesAsync(reports, cancellationToken), query.Page, query.Limit,
            counters?.Total ?? 0, new FailureReportSummary(counters?.Intervention ?? 0, counters?.Critical ?? 0,
                Math.Round(counters?.Average ?? 0, 1, MidpointRounding.AwayFromZero)));
    }

    public async Task<FailureReportResult> CreateAsync(CreateFailureReportRequest request, string teacherKey,
        string email, string ip, CancellationToken cancellationToken)
    {
        var subjectKey = request.ClaveMateria?.Trim().ToUpperInvariant();
        var group = request.Grupo?.Trim().ToUpperInvariant();
        var units = Clean(request.FailedUnits);
        var actions = Clean(request.PreventiveActions);
        if (string.IsNullOrWhiteSpace(subjectKey) || subjectKey.Length > 15 || string.IsNullOrWhiteSpace(group)
            || group.Length > 16 || request.PeriodoId < 1 || request.ReportingMonth is < 1 or > 12
            || request.TotalStudents < 1 || request.FailedStudents < 0 || request.FailedStudents > request.TotalStudents
            || units?.Length > 64 || actions?.Length > 4000)
            return Invalid("Revisa la materia, el grupo, el mes, los conteos y la extensión de los comentarios.");

        var subject = await main.Subjects.SingleOrDefaultAsync(item => item.Key == subjectKey, cancellationToken);
        if (subject is null)
        {
            var matches = await main.Subjects.Where(item => item.OfficialCode == subjectKey)
                .OrderBy(item => item.Key).Take(2).ToListAsync(cancellationToken);
            if (matches.Count != 1)
                return Invalid(matches.Count == 0 ? "La clave no corresponde a una materia del catálogo institucional."
                    : "La clave oficial corresponde a varias materias. Ingresa la clave interna.");
            subject = matches[0];
        }
        var canonicalKey = subject.Key;
        var matching = tutoring.FailureReports.AsNoTracking().Where(report => !report.IsDeleted
            && report.TeacherKey == teacherKey && report.SubjectKey == canonicalKey
            && report.Group == group && report.PeriodId == request.PeriodoId && report.ReportingMonth == request.ReportingMonth);
        var existing = await matching.SingleOrDefaultAsync(cancellationToken);
        if (existing is not null)
            return await ExistingAsync(existing, request, units, actions, cancellationToken);

        if (!await main.AcademicPeriods.AnyAsync(period => period.Id == request.PeriodoId, cancellationToken))
            return Invalid("El periodo seleccionado no existe.");
        if (!await main.Teachers.AnyAsync(teacher => teacher.Key == teacherKey && teacher.IsActive, cancellationToken))
            return Invalid("La cuenta no está vinculada a un docente activo.");

        var percentage = Math.Round(100m * request.FailedStudents / request.TotalStudents, 2, MidpointRounding.AwayFromZero);
        var item = new TutoringFailureReport
        {
            Id = Guid.NewGuid(), PeriodId = request.PeriodoId, TeacherKey = teacherKey, SubjectKey = canonicalKey,
            Group = group, ReportingMonth = request.ReportingMonth, TotalStudents = request.TotalStudents,
            FailedStudents = request.FailedStudents, FailurePercentage = percentage, FailedUnits = units,
            RiskLevel = percentage switch { >= 45 => "Critical", >= 30 => "High", >= 15 => "Medium", _ => "Low" },
            PreventiveActions = actions, CreatedBy = email, CreatedIp = ip
        };
        tutoring.FailureReports.Add(item);
        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_failure_reports_active" })
        {
            existing = await matching.SingleOrDefaultAsync(cancellationToken);
            return existing is null ? Duplicate() : await ExistingAsync(existing, request, units, actions, cancellationToken);
        }
        return new(FailureReportOutcome.Created, (await ToResponsesAsync([item], cancellationToken))[0]);
    }

    private async Task<IQueryable<TutoringFailureReport>> FilterSearchAsync(
        IQueryable<TutoringFailureReport> reports, string search, CancellationToken cancellationToken)
    {
        var term = Normalize(search);
        if (term.Length == 0)
            return reports;

        var keys = await reports.Select(item => new { item.SubjectKey, item.TeacherKey, item.Group })
            .Distinct().ToListAsync(cancellationToken);
        var subjectKeys = keys.Select(item => item.SubjectKey).Distinct().ToArray();
        var teacherKeys = keys.Select(item => item.TeacherKey).Distinct().ToArray();
        var subjects = await AcademicSubjectCatalog.ResolveAsync(main, subjectKeys, cancellationToken);
        var teachers = await GetTeachersAsync(teacherKeys, cancellationToken);

        var matchingSubjects = subjectKeys.Where(key => Normalize(key).Contains(term, StringComparison.Ordinal)
            || (subjects.TryGetValue(key, out var subject)
                && (Normalize(subject.Name).Contains(term, StringComparison.Ordinal)
                    || Normalize(subject.OfficialCode).Contains(term, StringComparison.Ordinal)))).ToArray();
        var matchingTeachers = teacherKeys.Where(key => Normalize(key).Contains(term, StringComparison.Ordinal)
            || (teachers.TryGetValue(key, out var name) && Normalize(name).Contains(term, StringComparison.Ordinal))).ToArray();
        var groups = keys.Select(item => item.Group).Distinct()
            .Where(group => Normalize(group).Contains(term, StringComparison.Ordinal)).ToArray();
        return reports.Where(item => matchingSubjects.Contains(item.SubjectKey) || matchingTeachers.Contains(item.TeacherKey)
            || groups.Contains(item.Group));
    }

    private async Task<IReadOnlyList<FailureReportResponse>> ToResponsesAsync(IReadOnlyList<TutoringFailureReport> items,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
            return [];

        var subjectKeys = items.Select(item => item.SubjectKey).Distinct().ToArray();
        var teacherKeys = items.Select(item => item.TeacherKey).Distinct().ToArray();
        var subjects = await AcademicSubjectCatalog.ResolveAsync(main, subjectKeys, cancellationToken);
        var teachers = await GetTeachersAsync(teacherKeys, cancellationToken);
        return items.Select(item => new FailureReportResponse(
            item.Id, item.PeriodId, item.TeacherKey, teachers.GetValueOrDefault(item.TeacherKey), item.SubjectKey,
            subjects.GetValueOrDefault(item.SubjectKey)?.Name, item.Group, item.ReportingMonth, item.TotalStudents,
            item.FailedStudents, item.FailurePercentage, item.FailedUnits, item.RiskLevel, item.PreventiveActions,
            item.FailurePercentage > InterventionThreshold, item.CreatedAt)).ToArray();
    }

    private Task<Dictionary<string, string>> GetTeachersAsync(string[] keys, CancellationToken cancellationToken) =>
        main.Teachers.Where(teacher => keys.Contains(teacher.Key))
            .Select(teacher => new { teacher.Key, Name = teacher.FirstName + " " + teacher.LastNames })
            .ToDictionaryAsync(teacher => teacher.Key, teacher => teacher.Name, cancellationToken);

    private async Task<FailureReportResult> ExistingAsync(TutoringFailureReport item, CreateFailureReportRequest request,
        string? units, string? actions, CancellationToken cancellationToken) =>
        item.TotalStudents == request.TotalStudents && item.FailedStudents == request.FailedStudents
            && item.FailedUnits == units && item.PreventiveActions == actions
            ? new(FailureReportOutcome.Existing, (await ToResponsesAsync([item], cancellationToken))[0])
            : Duplicate();

    private static string Normalize(string value) => string.Concat(value.Trim().Normalize(NormalizationForm.FormD)
        .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static FailureReportResult Invalid(string message) => new(FailureReportOutcome.Invalid, Message: message);
    private static FailureReportResult Duplicate() => new(FailureReportOutcome.Conflict,
        Message: "Ya existe un reporte de esa materia y grupo para el mes seleccionado.");
}
