using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;
using TecNM.Api.Modules.AcademicPeriods;

namespace TecNM.Api.Modules.Compliance;

public sealed record DeliveryScheduleChange(int EntregaNumero, string? ItemKey, int? AssignedDueDay);
public sealed record SaveDeliveryScheduleRequest(uint Version, IReadOnlyList<DeliveryScheduleChange?>? Items);
public sealed record DeliveryScheduleDocument(int EntregaNumero, int OrderInDelivery, string ItemKey, string FormatKey, string Title,
    bool Opcional, int FixedMonth, int DueYear, int MaxDay, int? AssignedDueDay, DateOnly? DueDate, string? TabKey);
public sealed record DeliveryScheduleResponse(string PeriodLabel, uint Version, IReadOnlyList<DeliveryScheduleDocument> Items);
public enum DeliveryScheduleOutcome { Saved, Invalid, Conflict }
public sealed record DeliveryScheduleResult(DeliveryScheduleOutcome Outcome, DeliveryScheduleResponse? Schedule = null);

public sealed record PendingDeliveryFormat(string Title, bool IsAssigned);
public sealed record DeliveryBlockingReport(int Number, IReadOnlyList<PendingDeliveryFormat> Pending);
public sealed record DeliveryReportProgress(int Number, int RequiredCount, IReadOnlyList<PendingDeliveryFormat> Pending,
    DeliveryBlockingReport? BlockingReport);

public sealed record TutorDeliveryQuery(int? EntregaNumero, short? Month, string? FormatKey, string? Status);
public sealed record TutorDeliveryGroup(int? Number, int? ReportingMonth, DeliveryReportProgress? Progress,
    IReadOnlyList<DeliverableListItem> Tasks);

internal sealed record DeliveryCompletion(int TotalTutors, int Expected, int Completed);

public sealed class DeliveryScheduleService(TecNMDbContext tutoring)
{
    private sealed record Document(int Report, int Order, string Key, string FormatKey, string Title, bool Optional = false, string? TabKey = null)
    {
        public string StorageKey => $"{Report}:{Key}";
    }

    private static readonly Document[] Catalog =
    [
        new(1, 1, "PlanTrabajo", "PlanTrabajo", "Plan de Trabajo"),
        new(1, 2, "DiagnosticoInicial", "DiagnosticoInicial", "Informe Diagnóstico"),
        new(1, 3, "Anexo14", "Anexo14", "Anexo 14 — Trayectoria Académica"),
        new(1, 4, "Anexo15", "Anexo15", "Anexo 15 — Desempeño Académico", true),
        new(1, 5, "Anexo19AMensual", "Anexo19AMensual", "Anexo 19-A — Reporte del Tutor"),
        new(1, 6, "ListaAsistencia", "SeguimientoMensual", "Lista de asistencia", TabKey: "lista_asistencia"),
        new(2, 1, "Anexo14", "Anexo14", "Anexo 14 — Trayectoria Académica"),
        new(2, 2, "Anexo15", "Anexo15", "Anexo 15 — Desempeño Académico", true),
        new(2, 3, "Anexo19AMensual", "Anexo19AMensual", "Anexo 19-A — Reporte del Tutor"),
        new(2, 4, "IndiceReprobacion", "SeguimientoMensual", "Índice de reprobación", TabKey: "seguimiento_ind_reprob"),
        new(2, 5, "ListaAsistencia", "SeguimientoMensual", "Lista de asistencia", TabKey: "lista_asistencia"),
        new(3, 1, "Anexo14", "Anexo14", "Anexo 14 — Trayectoria Académica"),
        new(3, 2, "Anexo15", "Anexo15", "Anexo 15 — Desempeño Académico", true),
        new(3, 3, "Anexo19AMensual", "Anexo19AMensual", "Anexo 19-A — Reporte del Tutor"),
        new(3, 4, "IndiceReprobacion", "SeguimientoMensual", "Índice de reprobación", TabKey: "seguimiento_ind_reprob"),
        new(3, 5, "ListaAsistencia", "SeguimientoMensual", "Lista de asistencia", TabKey: "lista_asistencia"),
        new(4, 1, "CaracteristicasGrupo", "SeguimientoFinal", "Características de grupo", TabKey: "caracteristicas_gpo"),
        new(4, 2, "IndiceReprobacionFinal", "SeguimientoFinal", "Índice de reprobación (Final)", TabKey: "resultados_indice_reprob"),
        new(4, 3, "Anexo19ReporteSemestral", "SeguimientoFinal", "Anexo 19 Reporte semestral", TabKey: "anexo_19_reporte_semestral"),
        new(4, 4, "InformeFinalTutores", "SeguimientoFinal", "Informe final de tutores", TabKey: PhotoEvidenceService.TabKey),
        new(5, 1, "InformeFinalCoordinacion", "SeguimientoFinal", "Informe final coordinación"),
    ];

    internal static IReadOnlyList<string> AlwaysOptionalFormatKeys { get; } = Catalog
        .GroupBy(doc => doc.FormatKey)
        .Where(group => group.All(doc => doc.Optional))
        .Select(group => group.Key)
        .ToArray();

    public async Task<DeliveryScheduleResponse?> GetAsync(int periodId, bool isAdmin, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return null;

        var schedule = await ReadScheduleAsync(periodId, cancellationToken);
        return ToResponse(period, schedule?.Version ?? 0, ReadDays(schedule), isAdmin);
    }

    internal async Task<IReadOnlyList<ComplianceFormatOption>?> GetFormatOptionsAsync(
        int periodId, int report, CancellationToken cancellationToken)
    {
        if (report is < 1 or > 4)
            return null;

        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return null;

        var month = period.Months[report - 1].Month;
        return Catalog.Where(doc => doc.Report == report).GroupBy(doc => doc.FormatKey)
            .Select(group => new ComplianceFormatOption(group.Key, FormatTitle(group.Key, group.First().Title),
                month, group.All(doc => doc.Optional), WorkbookTabs(report, group.Key)))
            .ToArray();
    }

    internal async Task<IReadOnlyList<DeliverableListItem>> AddDeliveryContextAsync(int periodId,
        IReadOnlyList<DeliverableListItem> tasks, CancellationToken cancellationToken)
    {
        if (tasks.Count == 0)
            return tasks;

        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return tasks;

        var schedule = await ReadScheduleAsync(periodId, cancellationToken);
        var days = ReadDays(schedule);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-6));

        return tasks.Select(task =>
        {
            var report = FindReport(period, task.FormatKey, task.ReportingMonth);
            if (report == 0)
                return task with { DelayLabel = ComplianceDelayFormatter.Format(task.DelayDays) };

            var month = period.Months[report - 1];
            var optional = Catalog.Where(doc => doc.Report == report && doc.FormatKey == task.FormatKey)
                .All(doc => doc.Optional);
            var isWorkbook = task.FormatKey is "SeguimientoMensual" or "SeguimientoFinal";
            var dueDate = Catalog.Where(doc => doc.Report == report && doc.FormatKey == task.FormatKey && (!isWorkbook || !doc.Optional))
                .Select(doc => ResolveDueDate(month, days, doc.StorageKey))
                .DefaultIfEmpty()
                .Max();
            DateOnly? resolvedDue = dueDate == default ? null : dueDate;
            DateOnly? graceDue = resolvedDue?.AddDays(ComplianceDelayFormatter.GraceToleranceDays);
            var effectiveDelay = task.Status == "Pending" && graceDue is { } g && today > g
                ? today.DayNumber - g.DayNumber
                : task.DelayDays;
            var referenceDate = task.Status == "Pending"
                ? today
                : (task.UpdatedAt is { } upd ? DateOnly.FromDateTime(upd.UtcDateTime.AddHours(-6)) : today);
            var rawTotalDelay = resolvedDue is { } d
                ? Math.Max(effectiveDelay, Math.Max(0, referenceDate.DayNumber - d.DayNumber))
                : effectiveDelay;
            return task with
            {
                DelayDays = effectiveDelay,
                TotalDelayDays = rawTotalDelay,
                DelayLabel = ComplianceDelayFormatter.Format(effectiveDelay),
                DueDate = resolvedDue,
                GraceDeadlineDate = graceDue,
                ToleranceDays = ComplianceDelayFormatter.GraceToleranceDays,
                ScheduledTabs = WorkbookTabs(report, task.FormatKey),
                DeliveryReport = new(report, month.Month, month.Year, optional)
            };
        }).ToArray();
    }

    private static ScheduledWorkbookTab[] WorkbookTabs(int report, string formatKey) => Catalog
        .Where(document => document.Report == report && document.FormatKey == formatKey && document.TabKey is not null)
        .OrderBy(document => document.Order)
        .Select(document => new ScheduledWorkbookTab(document.TabKey!, document.Title)).ToArray();

    public async Task<DateOnly?> GetDeadlineAsync(TutoringDeliverable item, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(item.PeriodId, cancellationToken);
        if (period is null)
            return null;

        var format = FormatKey(item.ReportType);
        var report = FindReport(period, format, item.ReportingMonth);
        if (report is < 1 or > 4)
            return null;

        var schedule = await ReadScheduleAsync(item.PeriodId, cancellationToken);
        var days = ReadDays(schedule);
        var month = period.Months[report - 1];
        var isWorkbook = format is "SeguimientoMensual" or "SeguimientoFinal";
        return Catalog.Where(doc => doc.Report == report && doc.FormatKey == format && (!isWorkbook || !doc.Optional))
            .Select(doc => ResolveDueDate(month, days, doc.StorageKey))
            .Max();
    }

    private Task<TutoringDeliverySchedule?> ReadScheduleAsync(int periodId, CancellationToken cancellationToken) =>
        tutoring.DeliverySchedules.AsNoTracking()
            .SingleOrDefaultAsync(item => item.PeriodId == periodId && !item.IsDeleted, cancellationToken);

    public async Task<IReadOnlyList<DeliveryReportProgress>?> GetProgressAsync(
        int periodId, string teacherKey, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        return period is null ? null : await ReadProgressAsync(period, periodId, teacherKey, cancellationToken);
    }

    public Task<DeliveryBlockingReport?> GetBlockingReportAsync(
        TutoringDeliverable item, CancellationToken cancellationToken) =>
        Task.FromResult<DeliveryBlockingReport?>(null);

    public async Task<IReadOnlyList<TutorDeliveryGroup>?> GetTutorDeliveryGroupsAsync(
        int periodId, string teacherKey, TutorDeliveryQuery query, CancellationToken cancellationToken)
    {
        if (periodId < 1 || query.EntregaNumero is < 1 or > 4 || query.Month is < 1 or > 12
            || (query.FormatKey is not null && ComplianceService.ToReportType(query.FormatKey) is null)
            || query.Status is not (null or "Pending" or "OnTime" or "Late"))
            return null;

        var period = await FindPeriodAsync(periodId, cancellationToken);
        var tasks = await ReadAssignmentsAsync(periodId, teacherKey, cancellationToken);
        tasks = (await AddDeliveryContextAsync(periodId, tasks, cancellationToken)).ToArray();
        var grouped = tasks.ToLookup(task => period is null ? 0 : FindReport(period, task.FormatKey, task.ReportingMonth));
        var progress = period is null ? [] : BuildProgress(grouped);
        var result = new List<TutorDeliveryGroup>();
        foreach (var report in progress)
        {
            if (query.EntregaNumero is not null && query.EntregaNumero != report.Number)
                continue;

            result.Add(new(report.Number, period!.Months[report.Number - 1].Month, report,
                FilterAssignments(grouped[report.Number], query).Select(task => task with
                {
                    ScheduledTabs = WorkbookTabs(report.Number, task.FormatKey)
                }).ToArray()));
        }

        if (query.EntregaNumero is null && FilterAssignments(grouped[0], query) is { Length: > 0 } unclassified)
            result.Add(new(null, null, null, unclassified));

        return result;
    }

    private static DeliverableListItem[] FilterAssignments(IEnumerable<DeliverableListItem> tasks, TutorDeliveryQuery query) =>
        tasks.Where(task => (query.Month is null || task.ReportingMonth == query.Month)
            && (query.FormatKey is null || task.FormatKey == query.FormatKey)
            && (query.Status is null || task.Status == query.Status)).ToArray();

    private async Task<DeliverableListItem[]> ReadAssignmentsAsync(
        int periodId, string? teacherKey, CancellationToken cancellationToken)
    {
        var trackedTypes = Catalog.Where(item => item.Report < 5)
            .Select(item => ComplianceService.ToReportType(item.FormatKey)).Distinct().ToArray();
        var tasks = await tutoring.Deliverables.AsNoTracking()
            .Where(task => task.PeriodId == periodId && (teacherKey == null || task.TeacherKey == teacherKey) && !task.IsDeleted
                && trackedTypes.Contains(task.ReportType))
            .OrderBy(task => task.ReportingMonth).ThenBy(task => task.ReportType).ThenBy(task => task.Id)
            .Select(task => new
            {
                task.Id, task.TeacherKey, task.PeriodId, task.ReportType, task.ReportingMonth,
                task.Status, task.DelayDays, task.UpdatedAt, task.ReviewedAt,
                task.VerifiedAt, task.VerifiedBy, task.VerificationNotes,
                task.CoordinatorSignedAt, task.CoordinatorSignedBy
            }).ToListAsync(cancellationToken);
        return tasks.Select(task => new DeliverableListItem(task.Id, task.TeacherKey, task.PeriodId,
            FormatKey(task.ReportType), task.ReportingMonth, task.Status, task.DelayDays,
            task.UpdatedAt, task.ReviewedAt)
        {
            DelayLabel = ComplianceDelayFormatter.Format(task.DelayDays),
            VerifiedAt = task.VerifiedAt,
            VerifiedBy = task.VerifiedBy,
            VerificationNotes = task.VerificationNotes,
            CoordinatorSignedAt = task.CoordinatorSignedAt,
            CoordinatorSignedBy = task.CoordinatorSignedBy
        }).ToArray();
    }

    internal async Task<DeliveryCompletion?> GetCompletionAsync(int periodId, string? teacherKey,
        CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return null;

        var tasks = await ReadAssignmentsAsync(periodId, teacherKey, cancellationToken);
        tasks = (await AddDeliveryContextAsync(periodId, tasks, cancellationToken)).ToArray();
        var byTutor = tasks.Select(task => (Task: task, Report: FindReport(period, task.FormatKey, task.ReportingMonth)))
            .Where(item => item.Report > 0).ToLookup(item => item.Task.DocenteClave);
        var keys = byTutor.Select(tutor => tutor.Key).ToArray();
        var activeTutors = await tutoring.Users.AsNoTracking()
            .Where(user => user.IsActive && user.DocenteClave != null && keys.Contains(user.DocenteClave))
            .Select(user => user.DocenteClave!).ToListAsync(cancellationToken);

        var expected = 0;
        var completed = 0;
        foreach (var tutor in activeTutors)
        {
            var progress = BuildProgress(byTutor[tutor].ToLookup(item => item.Report, item => item.Task));
            expected += progress.Sum(report => report.RequiredCount);
            completed += progress.Sum(report => report.RequiredCount - report.Pending.Count);
        }

        return new(activeTutors.Count, expected, completed);
    }

    private async Task<IReadOnlyList<DeliveryReportProgress>> ReadProgressAsync(
        Period period, int periodId, string teacherKey, CancellationToken cancellationToken)
    {
        var tasks = await ReadAssignmentsAsync(periodId, teacherKey, cancellationToken);
        tasks = (await AddDeliveryContextAsync(periodId, tasks, cancellationToken)).ToArray();
        return BuildProgress(tasks.ToLookup(task => FindReport(period, task.FormatKey, task.ReportingMonth)));
    }

    private static IReadOnlyList<DeliveryReportProgress> BuildProgress(ILookup<int, DeliverableListItem> assignments)
    {
        var reports = new List<DeliveryReportProgress>(4);
        for (var number = 1; number <= 4; number++)
        {
            var required = Catalog.Where(doc => doc.Report == number && !doc.Optional)
                .GroupBy(doc => doc.FormatKey).ToArray();
            var pending = new List<PendingDeliveryFormat>();
            foreach (var format in required)
            {
                var related = assignments[number].Where(task => task.FormatKey == format.Key);
                if (related.Any(task => task.Status is "OnTime" or "Late"))
                    continue;

                pending.Add(new(FormatTitle(format.Key, format.First().Title), related.Any()));
            }

            // Sin bloqueo secuencial: el tutor puede avanzar en reportes posteriores aun con pendientes previos.
            reports.Add(new(number, required.Length, pending, null));
        }

        return reports;
    }

    internal static DeliverableReportContext? ResolveReportContext(int periodId, string? periodLabel, string formatKey, short reportingMonth)
    {
        if (string.IsNullOrWhiteSpace(periodLabel))
            return null;

        var months = AcademicPeriodService.GetReportMonths(periodId, periodLabel);
        if (months.Length < 5)
            return null;

        var period = new Period(periodLabel, months);
        var report = FindReport(period, formatKey, reportingMonth);
        if (report == 0)
            return null;

        var month = period.Months[report - 1];
        var optional = Catalog.Where(doc => doc.Report == report && doc.FormatKey == formatKey)
            .All(doc => doc.Optional);
        return new DeliverableReportContext(report, month.Month, month.Year, optional);
    }

    private static int FindReport(Period period, string format, int month) => format switch
    {
        "PlanTrabajo" or "DiagnosticoInicial" => 1,
        "SeguimientoFinal" => 4,
        _ => Catalog.FirstOrDefault(doc =>
            doc.Report < 5 && doc.FormatKey == format && period.Months[doc.Report - 1].Month == month)?.Report ?? 0
    };

    private static string FormatTitle(string formatKey, string defaultTitle) => formatKey switch
    {
        "SeguimientoMensual" => "Seguimiento Mensual del Tutor",
        "SeguimientoFinal" => "Seguimiento Final del Tutor",
        _ => defaultTitle
    };

    internal static string FormatKey(string reportType) => reportType switch
    {
        FollowUpWorkbook.MonthlyReportType => "SeguimientoMensual",
        FollowUpWorkbook.FinalReportType => "SeguimientoFinal",
        _ => reportType
    };

    public async Task<DeliveryScheduleResult> SaveAsync(int periodId, SaveDeliveryScheduleRequest request,
        string email, string ip, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null || request.Items is not { Count: > 0 } items || items.Count > Catalog.Length)
            return new(DeliveryScheduleOutcome.Invalid);

        var schedule = await tutoring.DeliverySchedules
            .SingleOrDefaultAsync(item => item.PeriodId == periodId && !item.IsDeleted, cancellationToken);
        var currentDays = ReadDays(schedule);
        var desiredDays = new Dictionary<string, int>(currentDays);
        var seen = new HashSet<string>();
        foreach (var change in items)
        {
            if (change is null)
                return new(DeliveryScheduleOutcome.Invalid);

            var doc = Catalog.SingleOrDefault(item => item.Report == change.EntregaNumero && item.Key == change.ItemKey);
            if (doc is null || !seen.Add(doc.StorageKey))
                return new(DeliveryScheduleOutcome.Invalid);

            var month = period.Months[doc.Report - 1];
            if (change.AssignedDueDay is int day)
            {
                if (day < 1 || day > DateTime.DaysInMonth(month.Year, month.Month))
                    return new(DeliveryScheduleOutcome.Invalid);

                desiredDays[doc.StorageKey] = day;
            }
            else
            {
                desiredDays.Remove(doc.StorageKey);
            }
        }

        var currentVersion = schedule?.Version ?? 0;
        if (currentDays.Count == desiredDays.Count && currentDays.All(pair =>
            desiredDays.TryGetValue(pair.Key, out var day) && pair.Value == day))
            return new(DeliveryScheduleOutcome.Saved, ToResponse(period, currentVersion, currentDays, true));

        if (request.Version != currentVersion)
            return new(DeliveryScheduleOutcome.Conflict);

        if (schedule is null)
        {
            schedule = new TutoringDeliverySchedule { PeriodId = periodId, CreatedBy = email, CreatedIp = ip };
            tutoring.DeliverySchedules.Add(schedule);
        }
        else
        {
            schedule.UpdatedBy = email;
            schedule.UpdatedIp = ip;
        }

        schedule.DaysPayload = JsonSerializer.SerializeToElement(desiredDays);
        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new(DeliveryScheduleOutcome.Conflict);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return new(DeliveryScheduleOutcome.Conflict);
        }

        return new(DeliveryScheduleOutcome.Saved, ToResponse(period, schedule.Version, desiredDays, true));
    }

    private sealed record Period(string Label, DateOnly[] Months);

    private async Task<Period?> FindPeriodAsync(int periodId, CancellationToken cancellationToken)
    {
        if (periodId <= 0)
            return null;

        var label = await tutoring.AcademicPeriods.AsNoTracking()
            .Where(item => !item.IsDeleted && item.Id == periodId)
            .Select(item => item.Label).SingleOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(label))
            return null;

        var months = AcademicPeriodService.GetReportMonths(periodId, label);
        return months.Length == 0 ? null : new(label, months);
    }

    private static Dictionary<string, int> ReadDays(TutoringDeliverySchedule? schedule) =>
        schedule?.DaysPayload.Deserialize<Dictionary<string, int>>() ?? [];

    private static DateOnly? ResolveDueDate(DateOnly month, IReadOnlyDictionary<string, int> days, string key) =>
        days.TryGetValue(key, out var day) && day >= 1 && day <= DateTime.DaysInMonth(month.Year, month.Month)
            ? new DateOnly(month.Year, month.Month, day)
            : null;

    private static DeliveryScheduleResponse ToResponse(Period period, uint version,
        IReadOnlyDictionary<string, int> days, bool isAdmin)
    {
        var items = Catalog.Where(doc => isAdmin || doc.Report < 5).Select(doc =>
        {
            var month = period.Months[doc.Report - 1];
            var due = ResolveDueDate(month, days, doc.StorageKey);
            return new DeliveryScheduleDocument(doc.Report, doc.Order, doc.Key, doc.FormatKey, doc.Title, doc.Optional,
                month.Month, month.Year, DateTime.DaysInMonth(month.Year, month.Month), due?.Day, due, doc.TabKey);
        }).ToArray();
        return new(period.Label, version, items);
    }
}
