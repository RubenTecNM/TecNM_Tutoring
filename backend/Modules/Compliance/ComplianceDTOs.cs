using System.Text.Json;

namespace TecNM.Api.Modules.Compliance;

public sealed record ComplianceSummaryQuery(
    int PeriodoId, int Page = 1, int Limit = 20, short? Month = null,
    string? FormatKey = null, string? Status = null, string? Search = null);

public sealed record TeacherComplianceSummary(
    string DocenteClave, string DocenteName, int TotalDeliverables,
    int Pending, int OnTime, int Late, int TotalDelayDays);

public sealed record ComplianceSummaryPage(
    IReadOnlyList<TeacherComplianceSummary> Data, int Page, int Limit, int Total);

public sealed record DeliverableListItem(
    Guid Id, string DocenteClave, int PeriodoId, string FormatKey, short ReportingMonth,
    string Status, int DelayDays, DateTimeOffset? UpdatedAt, DateTimeOffset? ReviewedAt);

public sealed record DeliverableListPage(
    IReadOnlyList<DeliverableListItem> Data, int Page, int Limit, int Total);

public sealed record SaveDeliverableRequest(JsonElement FormPayload, bool Submit, string? TabKey);

public sealed record DeliverableFormTask(
    Guid Id, string DocenteClave, int PeriodoId, short ReportingMonth, string Status,
    int DelayDays, DateTimeOffset? UpdatedAt, IReadOnlyDictionary<string, string> PrefilledData,
    JsonElement FormPayload, DateTimeOffset? ReviewedAt, string FormatKey)
{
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
    public bool RequiresPhotoEvidence => false;
}

public sealed record DeliverableTab(string TabKey, string Label);

public enum DeliverableSaveOutcome { Saved, NotFound, Invalid, Conflict }

public sealed record DeliverableSaveResult(DeliverableSaveOutcome Outcome, DeliverableFormTask? Task = null);

public sealed record AssignPlanRequest(string? DocenteClave, int PeriodoId, short ReportingMonth);

public sealed record AssignDeliverableRequest(
    string? DocenteClave, int PeriodoId, short ReportingMonth, string? FormatKey);

public enum DeliverableAssignmentOutcome { Created, Existing, Invalid, Conflict }

public sealed record DeliverableAssignmentResult(DeliverableAssignmentOutcome Outcome, DeliverableFormTask? Task = null);
