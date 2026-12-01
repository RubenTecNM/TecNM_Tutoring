using Microsoft.EntityFrameworkCore;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Compliance;

internal sealed record ComplianceFormatOption(string FormatKey, string Title, int ReportingMonth, bool Optional);

public sealed record FormatComplianceOverview(string FormatKey, string Title, int ReportingMonth, bool Optional,
    int TotalTutors, int OnTime, int Late, int Pending, int Unassigned);

public sealed record FormatTutorEntry(string DocenteClave, string DocenteName, DeliverableListItem? Task);

public sealed class FormatComplianceService(MainDbContext main, TecNMDbContext tutoring, DeliveryScheduleService schedule)
{
    private sealed record TeacherRow(string Key, string Name);
    private sealed record FormatSnapshot(IReadOnlyList<ComplianceFormatOption> Formats, IReadOnlyList<TeacherRow> Teachers,
        ILookup<string, DeliverableListItem> Assignments);

    public async Task<IReadOnlyList<FormatComplianceOverview>?> GetOverviewAsync(
        int periodId, int report, CancellationToken cancellationToken)
    {
        var snapshot = await ReadSnapshotAsync(periodId, report, null, cancellationToken);
        if (snapshot is null)
            return null;

        var total = snapshot.Teachers.Count;
        return snapshot.Formats.Select(format =>
        {
            var assigned = snapshot.Assignments[format.FormatKey].DistinctBy(task => task.DocenteClave).ToArray();
            return new FormatComplianceOverview(format.FormatKey, format.Title, format.ReportingMonth, format.Optional,
                total, assigned.Count(task => task.Status == "OnTime"), assigned.Count(task => task.Status == "Late"),
                assigned.Count(task => task.Status == "Pending"), total - assigned.Length);
        }).ToArray();
    }

    public async Task<IReadOnlyList<FormatTutorEntry>?> GetTutorsAsync(
        int periodId, int report, string formatKey, CancellationToken cancellationToken)
    {
        var snapshot = await ReadSnapshotAsync(periodId, report, formatKey, cancellationToken);
        if (snapshot is null)
            return null;

        var assignments = snapshot.Assignments[formatKey].DistinctBy(task => task.DocenteClave)
            .ToDictionary(task => task.DocenteClave);
        return snapshot.Teachers.Select(teacher =>
            new FormatTutorEntry(teacher.Key, teacher.Name, assignments.GetValueOrDefault(teacher.Key))).ToArray();
    }

    private async Task<FormatSnapshot?> ReadSnapshotAsync(int periodId, int report, string? formatKey,
        CancellationToken cancellationToken)
    {
        var options = await schedule.GetFormatOptionsAsync(periodId, report, cancellationToken);
        if (options is null)
            return null;

        var formats = options.Where(option => formatKey is null || option.FormatKey == formatKey).ToArray();
        if (formats.Length == 0)
            return null;

        var teachers = await main.Teachers.Where(teacher => teacher.IsActive)
            .OrderBy(teacher => teacher.LastNames).ThenBy(teacher => teacher.FirstName).ThenBy(teacher => teacher.Key)
            .Select(teacher => new TeacherRow(teacher.Key, teacher.FirstName + " " + teacher.LastNames))
            .ToListAsync(cancellationToken);
        if (teachers.Count == 0)
            return new(formats, teachers, Array.Empty<DeliverableListItem>().ToLookup(task => task.FormatKey));

        var teachersInScope = teachers.Select(teacher => teacher.Key).ToArray();
        var types = formats.Select(format => ComplianceService.ToReportType(format.FormatKey)!).ToArray();
        var month = formats[0].ReportingMonth;
        var assignments = await tutoring.Deliverables.AsNoTracking()
            .Where(task => !task.IsDeleted && task.PeriodId == periodId && teachersInScope.Contains(task.TeacherKey)
                && types.Contains(task.ReportType)
                && (task.ReportingMonth == month || task.ReportType == "PlanTrabajo" || task.ReportType == "DiagnosticoInicial"
                    || task.ReportType == FollowUpWorkbook.FinalReportType))
            .OrderByDescending(task => task.UpdatedAt).ThenBy(task => task.Id)
            .Select(task => new
            {
                task.Id, task.TeacherKey, task.PeriodId, task.ReportType, task.ReportingMonth,
                task.Status, task.DelayDays, task.UpdatedAt, task.ReviewedAt
            })
            .ToListAsync(cancellationToken);

        return new(formats, teachers, assignments.Select(task =>
            new DeliverableListItem(task.Id, task.TeacherKey, task.PeriodId,
                DeliveryScheduleService.FormatKey(task.ReportType), task.ReportingMonth, task.Status,
                task.DelayDays, task.UpdatedAt, task.ReviewedAt)).ToLookup(task => task.FormatKey));
    }
}
