using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;
using TecNM.Api.Modules.AcademicPeriods;
using TecNM.Api.Modules.Compliance;

namespace TecNM.Api.Modules.Metrics;

public enum MatrixSaveOutcome { Saved, Invalid, Conflict }
public sealed record MatrixSaveResult(MatrixSaveOutcome Outcome, CoordinatorWorkbook? Workbook = null, string? Message = null);

public sealed class CoordinatorMatrixService(TecNMDbContext tutoring,
    TutorGroupAssignmentService groupAssignments)
{
    private static readonly JsonElement EmptyObject = JsonSerializer.SerializeToElement(new Dictionary<string, string>());
    private static readonly (string Key, string OddLabel, string EvenLabel, string SheetName)[] Sheets =
    [
        ("actividades", "actividades", "actividades", "actividades "),
        ("asesores", "asesores", "asesores", "asesores"),
        ("primero_y_tercero", "1º y 3º", "2º y 4º", "1°Y 3°"),
        ("quinto_y_septimo", "5º, 7º y 9º", "6º y 8º", "5° Y 7°")
    ];

    public async Task<CoordinatorWorkbook?> GetWorkbookAsync(int periodId, CancellationToken cancellationToken)
    {
        var label = await FindPeriodLabelAsync(periodId, cancellationToken);
        return label is null ? null : await ReadWorkbookAsync(periodId, label, cancellationToken);
    }

    public async Task<MatrixSaveResult> SaveTabAsync(int periodId, SaveCoordinatorWorkbookTab request, string email,
        string ip, CancellationToken cancellationToken)
    {
        if (periodId <= 0 || request.RowVersion < 1 || request.TabPayload.ValueKind != JsonValueKind.Object
            || !Sheets.Any(sheet => sheet.Key == request.TabKey))
            return new(MatrixSaveOutcome.Invalid);

        var label = await FindPeriodLabelAsync(periodId, cancellationToken);
        if (label is null)
            return new(MatrixSaveOutcome.Invalid);

        var syncGroups = request.TabKey is "primero_y_tercero" or "quinto_y_septimo";
        await using var transaction = syncGroups ? await tutoring.Database.BeginTransactionAsync(cancellationToken) : null;
        var tabQuery = Tabs(periodId).Where(item => item.TabKey == request.TabKey);
        var tab = await tabQuery.SingleOrDefaultAsync(cancellationToken);
        var completed = request.MarkCompleted ?? tab?.IsCompleted ?? false;
        var version = tab?.Version ?? 1;

        if (tab is null || !Matches(tab, request.TabPayload, completed))
        {
            if (version != request.RowVersion)
                return new(MatrixSaveOutcome.Conflict);

            if (tab is null)
            {
                tab = new() { PeriodId = periodId, TabKey = request.TabKey!, CreatedBy = email, CreatedIp = ip };
                tutoring.CoordinatorMatrixTabs.Add(tab);
            }
            else
            {
                tab.UpdatedBy = email;
                tab.UpdatedIp = ip;
            }

            tab.Payload = request.TabPayload;
            tab.IsCompleted = completed;
            tab.Version = version + 1;
            try
            {
                await tutoring.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException error) when (error is DbUpdateConcurrencyException
                || error.InnerException is PostgresException
                    { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "pk_tutoring_coordinator_matrix_tabs" })
            {
                tutoring.Entry(tab).State = EntityState.Detached;
                var current = await tabQuery.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
                if (current is null || !Matches(current, request.TabPayload, request.MarkCompleted ?? current.IsCompleted))
                    return new(MatrixSaveOutcome.Conflict);
            }
        }

        if (transaction is not null)
        {
            try
            {
                if (!await groupAssignments.SyncFromMatrixPayloadAsync(periodId, request.TabPayload, email, ip, cancellationToken))
                    return new(MatrixSaveOutcome.Conflict, Message: TutorGroupAssignmentService.GroupConflictMessage);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException error) when (error is DbUpdateConcurrencyException
                || error.InnerException is PostgresException
                    { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_tutor_group_assignments_active" })
            {
                return new(MatrixSaveOutcome.Conflict);
            }
        }

        return new(MatrixSaveOutcome.Saved, await ReadWorkbookAsync(periodId, label, cancellationToken));
    }

    private Task<string?> FindPeriodLabelAsync(int periodId, CancellationToken cancellationToken) =>
        tutoring.AcademicPeriods.AsNoTracking()
            .Where(period => !period.IsDeleted && period.Id == periodId && period.Id > 0)
            .Select(period => period.Label).SingleOrDefaultAsync(cancellationToken);

    private IQueryable<TutoringCoordinatorMatrixTab> Tabs(int periodId) =>
        tutoring.CoordinatorMatrixTabs.Where(item => item.PeriodId == periodId && !item.IsDeleted);

    private static bool Matches(TutoringCoordinatorMatrixTab tab, JsonElement payload, bool completed) =>
        tab.IsCompleted == completed && JsonElement.DeepEquals(tab.Payload, payload);

    private async Task<CoordinatorWorkbook> ReadWorkbookAsync(int periodId, string label, CancellationToken cancellationToken)
    {
        var reportMonths = AcademicPeriodService.GetReportMonths(periodId, label);
        var isOdd = reportMonths.Length > 0 && reportMonths[0].Month == 9;
        var monthNumbers = reportMonths.Select(date => date.Month).ToArray();
        var stored = await Tabs(periodId).AsNoTracking().ToDictionaryAsync(tab => tab.TabKey, cancellationToken);
        var tabs = Sheets.Select(sheet =>
        {
            var tab = stored.GetValueOrDefault(sheet.Key);
            var tabLabel = isOdd ? sheet.OddLabel : sheet.EvenLabel;
            var prefill = new Dictionary<string, object>
            {
                ["plantel"] = "TecNM Campus Monclova", ["periodo_id"] = periodId, ["periodo"] = label,
                ["hoja_excel"] = sheet.SheetName, ["semestre_paridad"] = isOdd ? "odd" : "even",
                ["meses_reporte"] = monthNumbers
            };
            return new CoordinatorWorkbookTab(sheet.Key, tabLabel, sheet.SheetName, tab?.IsCompleted ?? false,
                tab?.Version ?? 1, prefill, tab?.Payload ?? EmptyObject);
        }).ToArray();
        var version = 1 + stored.Values.Sum(tab => (long)tab.Version - 1);
        var updatedAt = stored.Values.Select(tab => (DateTimeOffset?)(tab.UpdatedAt ?? tab.CreatedAt)).Max();

        return new($"matrix-{periodId}", periodId, "MatrizControlCoordinacion", "Matriz de Control de Coordinación",
            "tutores a-d 2026.xlsx", "Draft", 0, (uint)Math.Min(version, uint.MaxValue), tabs, null, updatedAt);
    }
}
