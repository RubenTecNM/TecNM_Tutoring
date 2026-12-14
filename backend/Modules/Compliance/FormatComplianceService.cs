using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Compliance;

internal sealed record ComplianceFormatOption(string FormatKey, string Title, int ReportingMonth, bool Optional,
    IReadOnlyList<ScheduledWorkbookTab> ScheduledTabs);

public sealed record FormatComplianceOverview(string FormatKey, string Title, int ReportingMonth, bool Optional,
    int TotalTutors, int OnTime, int Late, int Pending, int Unassigned, IReadOnlyList<ScheduledWorkbookTab> ScheduledTabs,
    int UpdatedCount, DateTimeOffset? LatestUpdateAt);

public sealed record FormatTutorEntry(string DocenteClave, string DocenteName, DeliverableListItem? Task,
    bool HasUpdates, IReadOnlyList<string> UpdatedTabKeys);

public sealed class FormatComplianceService(TecNMDbContext tutoring, DeliveryScheduleService schedule)
{
    private sealed record TeacherRow(string Key, string Name);
    private sealed record FormatAssignment(DeliverableListItem Task, bool HasUpdates, IReadOnlyList<string> UpdatedTabKeys);
    private sealed record FormatSnapshot(IReadOnlyList<ComplianceFormatOption> Formats, IReadOnlyList<TeacherRow> Teachers,
        ILookup<string, FormatAssignment> Assignments);

    public async Task<IReadOnlyList<FormatComplianceOverview>?> GetOverviewAsync(
        int periodId, int report, CancellationToken cancellationToken)
    {
        var snapshot = await ReadSnapshotAsync(periodId, report, null, cancellationToken);
        if (snapshot is null)
            return null;

        var total = snapshot.Teachers.Count;
        return snapshot.Formats.Select(format =>
        {
            var assigned = snapshot.Assignments[format.FormatKey].DistinctBy(item => item.Task.DocenteClave).ToArray();
            var updated = assigned.Where(item => item.HasUpdates).Select(item => item.Task.UpdatedAt).ToArray();
            return new FormatComplianceOverview(format.FormatKey, format.Title, format.ReportingMonth, format.Optional,
                total, assigned.Count(item => item.Task.Status == "OnTime"),
                assigned.Count(item => item.Task.Status == "Late" || (item.Task.Status == "Pending" && item.Task.DelayDays > 0)),
                assigned.Count(item => item.Task.Status == "Pending"), total - assigned.Length, format.ScheduledTabs,
                updated.Length, updated.Max());
        }).ToArray();
    }

    public async Task<IReadOnlyList<FormatTutorEntry>?> GetTutorsAsync(
        int periodId, int report, string formatKey, CancellationToken cancellationToken)
    {
        var snapshot = await ReadSnapshotAsync(periodId, report, formatKey, cancellationToken);
        if (snapshot is null)
            return null;

        var assignments = snapshot.Assignments[formatKey].DistinctBy(item => item.Task.DocenteClave)
            .ToDictionary(item => item.Task.DocenteClave);
        return snapshot.Teachers.Select(teacher =>
        {
            var assigned = assignments.GetValueOrDefault(teacher.Key);
            return new FormatTutorEntry(teacher.Key, teacher.Name, assigned?.Task, assigned?.HasUpdates ?? false,
                assigned?.UpdatedTabKeys ?? []);
        }).ToArray();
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

        var teachers = await tutoring.Users.AsNoTracking()
            .Where(user => user.IsActive && user.DocenteClave != null)
            .OrderBy(user => user.Name).ThenBy(user => user.DocenteClave)
            .Select(user => new TeacherRow(user.DocenteClave!, user.Name))
            .ToListAsync(cancellationToken);
        if (teachers.Count == 0)
            return new(formats, teachers, Array.Empty<FormatAssignment>().ToLookup(item => item.Task.FormatKey));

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
                task.Status, task.DelayDays, task.UpdatedAt, task.ReviewedAt,
                task.VerifiedAt, task.VerifiedBy, task.VerificationNotes,
                task.CoordinatorSignedAt, task.CoordinatorSignedBy, task.FormPayload
            })
            .ToListAsync(cancellationToken);

        var baseItems = assignments.Select(task => new DeliverableListItem(
                task.Id, task.TeacherKey, task.PeriodId,
                DeliveryScheduleService.FormatKey(task.ReportType), task.ReportingMonth, task.Status,
                task.DelayDays, task.UpdatedAt, task.ReviewedAt)
            {
                DelayLabel = ComplianceDelayFormatter.Format(task.DelayDays),
                HasCapture = task.Status is "OnTime" or "Late" || HasCapture(task.FormPayload),
                VerifiedAt = task.VerifiedAt,
                VerifiedBy = task.VerifiedBy,
                VerificationNotes = task.VerificationNotes,
                CoordinatorSignedAt = task.CoordinatorSignedAt,
                CoordinatorSignedBy = task.CoordinatorSignedBy
            })
            .ToList();

        var enrichedItems = await schedule.AddDeliveryContextAsync(periodId, baseItems, cancellationToken);
        var captured = enrichedItems.Select((taskItem, idx) =>
        {
            var raw = assignments[idx];
            var tabKeys = ReadUpdatedTabs(raw.FormPayload);
            return new FormatAssignment(taskItem, taskItem.HasCapture, tabKeys);
        });
        return new(formats, teachers, captured.ToLookup(item => item.Task.FormatKey));
    }

    private static IReadOnlyList<string> ReadUpdatedTabs(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty("tabs", out var tabs)
            || tabs.ValueKind != JsonValueKind.Object)
            return [];

        return tabs.EnumerateObject()
            .Where(sheet => sheet.Value.ValueKind == JsonValueKind.Object && sheet.Value.EnumerateObject().Any())
            .Select(sheet => sheet.Name)
            .ToArray();
    }

    private static bool HasCapture(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object)
            return false;

        return payload.TryGetProperty("tabs", out var tabs)
            ? tabs.ValueKind == JsonValueKind.Object && tabs.EnumerateObject().Any(sheet =>
                sheet.Value.ValueKind == JsonValueKind.Object && sheet.Value.EnumerateObject().Any())
            : payload.EnumerateObject().Any();
    }
}
