using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;
using TecNM.Api.Modules.AcademicPeriods;

namespace TecNM.Api.Modules.Metrics;

public sealed class FailureReportService(TecNMDbContext tutoring, FailureAnalyticsSource failureAnalytics, MetricsGroupScope groupScope)
{
    private const decimal InterventionThreshold = 30;

    public async Task<FailureReportPage?> ListAsync(FailureReportQuery query, string? teacherKey,
        CancellationToken cancellationToken)
    {
        var offset = (query.Page - 1L) * query.Limit;
        if (!IsValidFilter(query) || query.Page < 1 || query.Limit is < 1 or > 100 || offset > int.MaxValue)
            return null;

        var reportMonths = query.EntregaNumero is null ? [] : await ReadReportMonthsAsync(query.PeriodoId, cancellationToken);
        if (!TryResolveMonth(query, reportMonths, out var month))
            return null;

        var filtered = await FilterAsync(query, month, teacherKey, cancellationToken);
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

    public async Task<ReportsAnalytics?> GetAnalyticsAsync(FailureReportQuery query, string? teacherKey,
        CancellationToken cancellationToken)
    {
        if (!IsValidFilter(query))
            return null;

        var reportMonths = await ReadReportMonthsAsync(query.PeriodoId, cancellationToken);
        if (!TryResolveMonth(query, reportMonths, out var month))
            return null;

        var monthly = await failureAnalytics.GetMonthlyAsync(query, month, teacherKey, cancellationToken);
        var referralCounts = await failureAnalytics.GetReferralsAsync(
            query.PeriodoId, month, reportMonths, teacherKey, cancellationToken);
        var referralBase = query.RiskLevel is null && string.IsNullOrWhiteSpace(query.Search)
            ? monthly
            : await failureAnalytics.GetMonthlyAsync(query with { RiskLevel = null, Search = null },
                month, teacherKey, cancellationToken);
        var totalReferrals = referralCounts.Sum(item => item.Count);
        var countsByArea = referralCounts.GroupBy(item => item.Area)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Count));
        var byArea = totalReferrals == 0
            ? []
            : FailureAnalyticsSource.InstitutionalReferralAreas
                .Select((entry, order) =>
                {
                    var count = countsByArea.GetValueOrDefault(entry.Code);
                    return (Metric: new ReferralAreaMetric(entry.Code, entry.Label, count, Percentage(count, totalReferrals)), Order: order);
                })
                .OrderByDescending(item => item.Metric.Percentage)
                .ThenByDescending(item => item.Metric.Count)
                .ThenBy(item => item.Order)
                .Select(item => item.Metric)
                .ToArray();
        var countsByMonth = referralCounts.GroupBy(item => item.Month)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Count));
        var enrolledByMonth = referralBase.ToDictionary(item => item.Month, item => item.TotalStudents);
        var byMonth = countsByMonth.Keys.Union(enrolledByMonth.Keys).Order().Select(reportingMonth =>
        {
            var count = countsByMonth.GetValueOrDefault(reportingMonth);
            var enrolled = enrolledByMonth.GetValueOrDefault(reportingMonth);
            return new MonthlyReferralMetric(reportingMonth, count, enrolled > 0 ? enrolled : null,
                enrolled > 0 ? Percentage(count, enrolled) : null);
        }).ToArray();

        return new ReportsAnalytics(monthly, byArea, totalReferrals, byMonth);
    }

    private async Task<DateOnly[]> ReadReportMonthsAsync(int periodId, CancellationToken cancellationToken)
    {
        var label = await tutoring.AcademicPeriods.AsNoTracking()
            .Where(period => !period.IsDeleted && period.Id == periodId)
            .Select(period => period.Label).SingleOrDefaultAsync(cancellationToken);
        return label is null ? [] : AcademicPeriodService.GetReportMonths(periodId, label);
    }

    private static bool TryResolveMonth(FailureReportQuery query, DateOnly[] reportMonths, out short? month)
    {
        month = query.Month;
        if (query.EntregaNumero is not { } number)
            return true;
        if (number > reportMonths.Length)
            return false;

        month = (short)reportMonths[number - 1].Month;
        return query.Month is null || query.Month == month;
    }

    private async Task<IQueryable<TutoringFailureReport>> FilterAsync(FailureReportQuery query, short? month, string? teacherKey,
        CancellationToken cancellationToken)
    {
        var filtered = tutoring.FailureReports.AsNoTracking()
            .Where(report => !report.IsDeleted && report.PeriodId == query.PeriodoId);
        if (teacherKey is not null)
            filtered = filtered.Where(report => report.TeacherKey == teacherKey);
        if (month is { } reportingMonth)
            filtered = filtered.Where(report => report.ReportingMonth == reportingMonth);
        filtered = MetricsGroupScope.Restrict(filtered, await groupScope.ReadAsync(query.PeriodoId, teacherKey, cancellationToken));
        if (query.RiskLevel is { } risk)
            filtered = filtered.Where(report => report.RiskLevel == risk);
        if (!string.IsNullOrWhiteSpace(query.Search))
            filtered = await FilterSearchAsync(filtered, query.Search, cancellationToken);

        return filtered;
    }

    private static bool IsValidFilter(FailureReportQuery query) =>
        query.PeriodoId >= 1 && query.Month is not (< 1 or > 12) && query.EntregaNumero is not (< 1 or > 5)
        && query.Search?.Length is not > 160
        && query.RiskLevel is null or "Low" or "Medium" or "High" or "Critical";

    private static decimal Percentage(long count, long total) =>
        Math.Round(100m * count / total, 1, MidpointRounding.AwayFromZero);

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

        var groups = await groupScope.ReadAsync(request.PeriodoId, teacherKey, cancellationToken);
        if (!MetricsGroupScope.Allows(groups, group))
            return Invalid("Selecciona un grupo asignado a tu tutoría en este periodo.");

        var subject = await tutoring.Subjects.AsNoTracking()
            .SingleOrDefaultAsync(item => !item.IsDeleted && item.Key == subjectKey, cancellationToken);
        if (subject is null)
        {
            var matches = await tutoring.Subjects.AsNoTracking()
                .Where(item => !item.IsDeleted && item.OfficialCode == subjectKey)
                .OrderBy(item => item.Key).Take(2).ToListAsync(cancellationToken);
            if (matches.Count > 1)
                return Invalid("La clave oficial corresponde a varias materias. Ingresa la clave interna.");
            subject = matches.FirstOrDefault();
        }
        var canonicalKey = subject?.Key ?? subjectKey;
        var matching = tutoring.FailureReports.AsNoTracking().Where(report => !report.IsDeleted
            && report.TeacherKey == teacherKey && report.SubjectKey == canonicalKey
            && report.Group == group && report.PeriodId == request.PeriodoId && report.ReportingMonth == request.ReportingMonth);
        var existing = await matching.SingleOrDefaultAsync(cancellationToken);
        if (existing is not null)
            return await ExistingAsync(existing, request, units, actions, cancellationToken);

        if (!await tutoring.AcademicPeriods.AsNoTracking().AnyAsync(period => !period.IsDeleted && period.Id == request.PeriodoId, cancellationToken))
            return Invalid("El periodo seleccionado no existe.");
        if (!await tutoring.Users.AsNoTracking().AnyAsync(user => user.DocenteClave == teacherKey && user.IsActive, cancellationToken))
            return Invalid("La cuenta no está vinculada a un docente activo.");

        var percentage = Math.Round(100m * request.FailedStudents / request.TotalStudents, 2, MidpointRounding.AwayFromZero);
        var item = new TutoringFailureReport
        {
            Id = Guid.NewGuid(), PeriodId = request.PeriodoId, TeacherKey = teacherKey, SubjectKey = canonicalKey,
            Group = group, ReportingMonth = request.ReportingMonth, TotalStudents = request.TotalStudents,
            FailedStudents = request.FailedStudents, FailurePercentage = percentage, FailedUnits = units,
            RiskLevel = ClassifyRisk(percentage),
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
        var subjects = await AcademicSubjectCatalog.ResolveAsync(tutoring, subjectKeys, cancellationToken);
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
        var subjects = await AcademicSubjectCatalog.ResolveAsync(tutoring, subjectKeys, cancellationToken);
        var teachers = await GetTeachersAsync(teacherKeys, cancellationToken);
        return items.Select(item => new FailureReportResponse(
            item.Id, item.PeriodId, item.TeacherKey, teachers.GetValueOrDefault(item.TeacherKey), item.SubjectKey,
            subjects.GetValueOrDefault(item.SubjectKey)?.Name, item.Group, item.ReportingMonth, item.TotalStudents,
            item.FailedStudents, item.FailurePercentage, item.FailedUnits, item.RiskLevel, item.PreventiveActions,
            item.FailurePercentage > InterventionThreshold, item.CreatedAt)).ToArray();
    }

    private Task<Dictionary<string, string>> GetTeachersAsync(string[] keys, CancellationToken cancellationToken) =>
        tutoring.Users.AsNoTracking()
            .Where(user => user.DocenteClave != null && keys.Contains(user.DocenteClave))
            .Select(user => new { Key = user.DocenteClave!, user.Name })
            .ToDictionaryAsync(user => user.Key, user => user.Name, cancellationToken);

    private async Task<FailureReportResult> ExistingAsync(TutoringFailureReport item, CreateFailureReportRequest request,
        string? units, string? actions, CancellationToken cancellationToken) =>
        item.TotalStudents == request.TotalStudents && item.FailedStudents == request.FailedStudents
            && item.FailedUnits == units && item.PreventiveActions == actions
            ? new(FailureReportOutcome.Existing, (await ToResponsesAsync([item], cancellationToken))[0])
            : Duplicate();

    internal static string ClassifyRisk(decimal percentage) => percentage switch
    {
        >= 45 => "Critical", >= 30 => "High", >= 15 => "Medium", _ => "Low"
    };

    internal static string Normalize(string value) => string.Concat(value.Trim().Normalize(NormalizationForm.FormD)
        .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static FailureReportResult Invalid(string message) => new(FailureReportOutcome.Invalid, Message: message);
    private static FailureReportResult Duplicate() => new(FailureReportOutcome.Conflict,
        Message: "Ya existe un reporte de esa materia y grupo para el mes seleccionado.");
}
