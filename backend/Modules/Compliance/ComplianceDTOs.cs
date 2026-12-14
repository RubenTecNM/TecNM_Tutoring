using System.Text.Json;
using System.Text.Json.Serialization;

namespace TecNM.Api.Modules.Compliance;

public static class ComplianceDelayFormatter
{
    public const int GraceToleranceDays = 5;

    public static string? Format(int delayDays)
    {
        if (delayDays <= 0) return null;
        if (delayDays < 7)
            return delayDays == 1 ? "1 día" : $"{delayDays} días";
        if (delayDays < 30)
        {
            var weeks = delayDays / 7;
            var remDays = delayDays % 7;
            var wLabel = weeks == 1 ? "1 semana" : $"{weeks} semanas";
            return remDays == 0 ? wLabel : $"{wLabel} y {(remDays == 1 ? "1 día" : $"{remDays} días")}";
        }
        var months = delayDays / 30;
        var rem = delayDays % 30;
        var mLabel = months == 1 ? "1 mes" : $"{months} meses";
        if (rem < 7)
            return rem == 0 ? mLabel : $"{mLabel} y {(rem == 1 ? "1 día" : $"{rem} días")}";
        var remWeeks = rem / 7;
        return $"{mLabel} y {(remWeeks == 1 ? "1 semana" : $"{remWeeks} semanas")}";
    }
}

public sealed record VerifyDeliverableRequest(string? Notes);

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
    public DateOnly? DueDate { get; init; }
    public DateOnly? GraceDeadlineDate { get; init; }
    public int ToleranceDays { get; init; } = ComplianceDelayFormatter.GraceToleranceDays;
    public int TotalDelayDays { get; init; }
    public string? DelayLabel { get; init; }
    public bool HasCapture { get; init; }
    public DateTimeOffset? VerifiedAt { get; init; }
    public string? VerifiedBy { get; init; }
    public string? VerificationNotes { get; init; }
    public DateTimeOffset? CoordinatorSignedAt { get; init; }
    public string? CoordinatorSignedBy { get; init; }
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
    public DateOnly? DueDate { get; init; }
    public DateOnly? GraceDeadlineDate { get; init; }
    public int ToleranceDays { get; init; } = ComplianceDelayFormatter.GraceToleranceDays;
    public int TotalDelayDays { get; init; }
    public string? DelayLabel { get; init; }
    public short? CarriedOverFromMonth { get; init; }
    public DateTimeOffset? VerifiedAt { get; init; }
    public string? VerifiedBy { get; init; }
    public string? VerificationNotes { get; init; }
    public DateTimeOffset? CoordinatorSignedAt { get; init; }
    public string? CoordinatorSignedBy { get; init; }
    public bool HasTutorDigitalSignature { get; init; }
    public bool HasCoordinatorDigitalSignature { get; init; }
    [JsonIgnore] public string? TutorDigitalSignatureDataUrl { get; init; }
    [JsonIgnore] public string? CoordinatorDigitalSignatureDataUrl { get; init; }
    [JsonIgnore] public string? CoordinatorSignerName { get; init; }
    public IReadOnlyList<GroupStudentItem> GroupStudents { get; init; } = [];
    public IReadOnlyList<GroupSubjectItem> GroupSubjects { get; init; } = [];
    public IReadOnlyList<SuggestedIndividualSession> SuggestedIndividualSessions { get; init; } = [];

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

public enum DeliverableSaveOutcome { Saved, NotFound, Invalid, Conflict, Blocked, EvidenceCount, EvidenceSize, EvidenceType, SignatureRequired }

public sealed record DeliverableSaveResult(DeliverableSaveOutcome Outcome, DeliverableFormTask? Task = null,
    DeliveryBlockingReport? BlockingReport = null);

public sealed record AssignPlanRequest(string? DocenteClave, int PeriodoId, short ReportingMonth);

public sealed record AssignDeliverableRequest(
    string? DocenteClave, int PeriodoId, short ReportingMonth, string? FormatKey);

public sealed record AssignReportDeliverablesRequest(
    string? DocenteClave, int PeriodoId, int EntregaNumero);

public sealed record AssignReportDeliverablesResponse(
    int AssignedCount, int ExistingCount, IReadOnlyList<DeliverableFormTask> Tasks);

public enum DeliverableAssignmentOutcome { Created, Existing, Invalid, Conflict }
public enum DeliverableUnassignOutcome { Deleted, NotFound, Conflict }

public sealed record DeliverableAssignmentResult(DeliverableAssignmentOutcome Outcome, DeliverableFormTask? Task = null);

public sealed record SuggestedIndividualSession(
    string Matricula, string StudentName, string SessionDate, string Reason,
    string ReferredArea, bool Referred, string SourceLabel);
