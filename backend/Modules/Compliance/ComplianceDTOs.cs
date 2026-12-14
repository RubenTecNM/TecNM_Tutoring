using System.Text.Json;

namespace TecNM.Api.Modules.Compliance;

public sealed record ComplianceSummaryQuery(
    int PeriodoId, int Page = 1, int Limit = 20, short? Month = null,
    string? FormatKey = null, string? Status = null, string? Search = null);

public sealed record TeacherComplianceSummary(
    string DocenteClave, string DocenteName, int TotalDeliverables, int RequiredTotal,
    int Pending, int PendingRequired, int PendingOptional, int OnTime, int Late, int TotalDelayDays);

public sealed record ComplianceSummaryTotals(
    int TotalDeliverables, int RequiredTotal, int Pending, int PendingRequired, int PendingOptional,
    int OnTime, int Late, int TotalDelayDays);

public sealed record ComplianceSummaryPage(
    IReadOnlyList<TeacherComplianceSummary> Data, int Page, int Limit, int Total, ComplianceSummaryTotals Summary);

public sealed record ScheduledWorkbookTab(string TabKey, string Label);
public sealed record DeliverableReportContext(int Number, int Month, int Year, bool Optional);
public sealed record GroupStudentItem(int ListNumber, string ControlNumber, string FullName);
public sealed record GroupSubjectItem(int Order, string SubjectCode, string SubjectName, string TeacherName);

public sealed record DeliverableListItem(
    Guid Id, string DocenteClave, int PeriodoId, string FormatKey, short ReportingMonth,
    string Status, int DelayDays, DateTimeOffset? UpdatedAt, DateTimeOffset? ReviewedAt)
{
    public IReadOnlyList<ScheduledWorkbookTab> ScheduledTabs { get; init; } = [];
    public DeliverableReportContext? DeliveryReport { get; init; }
}

public sealed record DeliverableListPage(
    IReadOnlyList<DeliverableListItem> Data, int Page, int Limit, int Total);

public sealed record SaveDeliverableRequest(JsonElement FormPayload, bool Submit, string? TabKey);
public sealed record SaveDeliverableMultipart(string? FormPayload, bool Submit, string? TabKey,
    List<IFormFile>? PhotoEvidenceFiles);

public sealed record DeliverableFormTask(
    Guid Id, string DocenteClave, int PeriodoId, short ReportingMonth, string Status,
    int DelayDays, DateTimeOffset? UpdatedAt, IReadOnlyDictionary<string, string> PrefilledData,
    JsonElement FormPayload, DateTimeOffset? ReviewedAt, string FormatKey)
{
    public DeliveryBlockingReport? BlockingReport { get; init; }
    public DeliverableReportContext? DeliveryReport { get; init; }
    public IReadOnlyList<GroupStudentItem> GroupStudents { get; init; } = [];
    public IReadOnlyList<GroupSubjectItem> GroupSubjects { get; init; } = [];

    public string Title => FormatKey switch
    {
        "SeguimientoFinal" => "Seguimiento Final del Tutor",
        "SeguimientoMensual" => "Seguimiento Mensual del Tutor",
        "Anexo14" => "Anexo 14 — Trayectoria Académica",
        "Anexo15" => "Anexo 15 — Desempeño Académico",
        "Anexo19AMensual" => "Anexo 19-A — Reporte Mensual del Tutor",
        "DiagnosticoInicial" => "Informe del Diagnóstico",
        _ => "Plan de trabajo del tutor"
    };

    public bool HasTabs => Tabs is not null;
    public IReadOnlyList<DeliverableTab>? Tabs => FormatKey switch
    {
        "SeguimientoMensual" => FollowUpWorkbook.MonthlyTabs,
        "SeguimientoFinal" => FollowUpWorkbook.FinalTabs,
        _ => null
    };
    public bool RequiresPhotoEvidence => FormatKey == "SeguimientoFinal";
    public IReadOnlyList<DeliverablePhoto> PhotoEvidence { get; init; } = [];
}

public sealed record DeliverableTab(string TabKey, string Label, bool RequiresPhotoEvidence = false);

public enum DeliverableSaveOutcome { Saved, NotFound, Invalid, Conflict, Blocked, EvidenceCount, EvidenceSize, EvidenceType }

public sealed record DeliverableSaveResult(DeliverableSaveOutcome Outcome, DeliverableFormTask? Task = null,
    DeliveryBlockingReport? BlockingReport = null);

public sealed record AssignPlanRequest(string? DocenteClave, int PeriodoId, short ReportingMonth);

public sealed record AssignDeliverableRequest(
    string? DocenteClave, int PeriodoId, short ReportingMonth, string? FormatKey);

public enum DeliverableAssignmentOutcome { Created, Existing, Invalid, Conflict }

public sealed record DeliverableAssignmentResult(DeliverableAssignmentOutcome Outcome, DeliverableFormTask? Task = null);
