using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;
using TecNM.Api.Modules.Compliance;

namespace TecNM.Api.Modules.Metrics;

public sealed record SemesterReadiness(int PeriodoId, int TotalTutors, int CompletedDeliveries, int TotalExpectedDeliveries,
    decimal CompliancePercentage, int RequiredThresholdPercentage, bool CanGenerateFinalReport);
public sealed record FinalizeSemesterReport(int PeriodoId);
public enum SemesterReportOutcome { Saved, Invalid, Conflict, ThresholdNotMet }
public sealed record SemesterReportResult(SemesterReportOutcome Outcome, CoordinatorWorkbook? Workbook = null,
    SemesterReadiness? Readiness = null);

public sealed class SemesterReportService(TecNMDbContext tutoring, DeliveryScheduleService compliance, TimeProvider clock)
{
    private const int Threshold = 90;
    private static readonly JsonElement EmptyObject = JsonSerializer.SerializeToElement(new Dictionary<string, string>());
    private sealed record StoredTab(JsonElement Payload, bool IsCompleted, int Version);

    public async Task<SemesterReadiness?> GetReadinessAsync(int periodId, CancellationToken cancellationToken,
        string? teacherKey)
    {
        if (teacherKey is not null)
            return await MeasureAsync(periodId, cancellationToken, teacherKey);

        var report = await FindReport(periodId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return ReadClosure(report) ?? await MeasureAsync(periodId, cancellationToken);
    }

    public async Task<CoordinatorWorkbook?> GetWorkbookAsync(int periodId, CancellationToken cancellationToken)
    {
        var report = await FindReport(periodId).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        var readiness = ReadClosure(report) ?? await MeasureAsync(periodId, cancellationToken);
        return readiness is null ? null : ToWorkbook(periodId, report, readiness);
    }

    public async Task<SemesterReportResult> SaveTabAsync(int periodId, SaveCoordinatorWorkbookTab request, string email, string ip,
        CancellationToken cancellationToken)
    {
        if (request.TabKey is not ("hoja1" or "hoja2") || request.RowVersion < 1
            || request.TabPayload.ValueKind != JsonValueKind.Object)
            return new(SemesterReportOutcome.Invalid);

        var readiness = await MeasureAsync(periodId, cancellationToken);
        if (readiness is null)
            return new(SemesterReportOutcome.Invalid);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var report = await FindReport(periodId).SingleOrDefaultAsync(cancellationToken);
            if (report?.FinalizedAt is not null)
                return new(SemesterReportOutcome.Conflict);

            var tabs = ReadTabs(report);
            var current = tabs.GetValueOrDefault(request.TabKey) ?? new StoredTab(EmptyObject, false, 1);
            var completed = request.MarkCompleted ?? current.IsCompleted;
            if (current.IsCompleted == completed && JsonElement.DeepEquals(current.Payload, request.TabPayload))
                return new(SemesterReportOutcome.Saved, ToWorkbook(periodId, report, readiness));
            if (current.Version != request.RowVersion)
                return new(SemesterReportOutcome.Conflict);

            tabs[request.TabKey] = new(request.TabPayload, completed, current.Version + 1);
            report = PrepareEdit(report, periodId, email, ip);
            report.TabsPayload = JsonSerializer.SerializeToElement(tabs);
            if (await TrySaveAsync(cancellationToken))
                return new(SemesterReportOutcome.Saved, ToWorkbook(periodId, report, readiness));
        }

        return new(SemesterReportOutcome.Conflict);
    }

    public async Task<SemesterReportResult> FinalizeAsync(int periodId, string email, string ip,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var report = await FindReport(periodId).SingleOrDefaultAsync(cancellationToken);
            if (ReadClosure(report) is { } previous)
                return new(SemesterReportOutcome.Saved, ToWorkbook(periodId, report, previous));

            var readiness = await MeasureAsync(periodId, cancellationToken);
            if (readiness is null)
                return new(SemesterReportOutcome.Invalid);
            if (!readiness.CanGenerateFinalReport)
                return new(SemesterReportOutcome.ThresholdNotMet, Readiness: readiness);

            report = PrepareEdit(report, periodId, email, ip);
            report.ClosurePayload = JsonSerializer.SerializeToElement(readiness);
            // PostgreSQL stores timestamps with microsecond precision.
            var finalizedAt = clock.GetUtcNow();
            report.FinalizedAt = finalizedAt.AddTicks(-(finalizedAt.Ticks % TimeSpan.TicksPerMicrosecond));
            if (await TrySaveAsync(cancellationToken))
                return new(SemesterReportOutcome.Saved, ToWorkbook(periodId, report, readiness));
        }

        return new(SemesterReportOutcome.Conflict);
    }

    private async Task<SemesterReadiness?> MeasureAsync(int periodId, CancellationToken cancellationToken,
        string? teacherKey = null)
    {
        var progress = await compliance.GetCompletionAsync(periodId, teacherKey, cancellationToken);
        if (progress is null)
            return null;

        var percentage = progress.Expected > 0 ? 100m * progress.Completed / progress.Expected : 0;
        return new(periodId, progress.TotalTutors, progress.Completed, progress.Expected,
            Math.Round(percentage, 2, MidpointRounding.AwayFromZero), Threshold,
            teacherKey is null && progress.Expected > 0 && percentage >= Threshold);
    }

    private IQueryable<TutoringSemesterReport> FindReport(int periodId) =>
        tutoring.SemesterReports.Where(item => item.PeriodId == periodId && !item.IsDeleted);

    private TutoringSemesterReport PrepareEdit(TutoringSemesterReport? report, int periodId, string email, string ip)
    {
        if (report is null)
        {
            report = new() { PeriodId = periodId, TabsPayload = EmptyObject, CreatedBy = email, CreatedIp = ip };
            tutoring.SemesterReports.Add(report);
        }
        else
        {
            report.UpdatedBy = email;
            report.UpdatedIp = ip;
        }

        return report;
    }

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException
            || error.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "tutoring_semester_reports_pkey" })
        {
            tutoring.ChangeTracker.Clear();
            return false;
        }
    }

    private static Dictionary<string, StoredTab> ReadTabs(TutoringSemesterReport? report) =>
        report?.TabsPayload.Deserialize<Dictionary<string, StoredTab>>() ?? [];

    private static SemesterReadiness? ReadClosure(TutoringSemesterReport? report) =>
        report?.ClosurePayload?.Deserialize<SemesterReadiness>();

    private static CoordinatorWorkbook ToWorkbook(int periodId, TutoringSemesterReport? report, SemesterReadiness readiness)
    {
        var tabs = ReadTabs(report);
        var prefill = new Dictionary<string, object>
        {
            ["plantel"] = "TecNM Campus Monclova", ["periodo_id"] = periodId,
            ["total_tutores"] = readiness.TotalTutors, ["porcentaje_cumplimiento"] = readiness.CompliancePercentage,
            ["umbral_requerido"] = readiness.RequiredThresholdPercentage
        };
        CoordinatorWorkbookTab Tab(string key, string label)
        {
            var tab = tabs.GetValueOrDefault(key) ?? new StoredTab(EmptyObject, false, 1);
            return new(key, label, key == "hoja1" ? "Hoja1" : "Hoja2", tab.IsCompleted, tab.Version, prefill, tab.Payload);
        }

        var status = report?.FinalizedAt is not null ? "Finalized" : readiness.CanGenerateFinalReport ? "Ready" : "Draft";
        return new($"semester-{periodId}", periodId, "ReporteSemestralCoordinador",
            "Reporte Semestral del Coordinador Institucional de Tutoría", "REPORTE SEMESTRAL DEL COORNADOR  EDITABLE.xlsx",
            status, readiness.CompliancePercentage, report?.RowVersion ?? 1,
            [Tab("hoja1", "hoja1 — Concentrado General"), Tab("hoja2", "hoja2 — Indicadores y Evidencias")],
            report?.FinalizedAt, report?.UpdatedAt);
    }
}
