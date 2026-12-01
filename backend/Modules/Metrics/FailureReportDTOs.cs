namespace TecNM.Api.Modules.Metrics;

public sealed record FailureReportQuery(
    int PeriodoId, int Page = 1, int Limit = 10, short? Month = null,
    string? RiskLevel = null, string? Search = null);

public sealed record CreateFailureReportRequest(
    int PeriodoId, string? ClaveMateria, string? Grupo, short ReportingMonth,
    int TotalStudents, int FailedStudents, string? FailedUnits, string? PreventiveActions);

public sealed record FailureReportResponse(
    Guid Id, int PeriodoId, string DocenteClave, string? DocenteName, string ClaveMateria, string? SubjectName,
    string Grupo, short ReportingMonth, int TotalStudents, int FailedStudents, decimal FailurePercentage,
    string? FailedUnits, string RiskLevel, string? PreventiveActions, bool RequiresIntervention, DateTimeOffset CreatedAt);

public sealed record FailureReportSummary(int InterventionCount, int CriticalCount, decimal AvgFailure);

public sealed record FailureReportPage(IReadOnlyList<FailureReportResponse> Data, int Page, int Limit,
    int Total, FailureReportSummary Summary);

public enum FailureReportOutcome { Created, Existing, Invalid, Conflict }
public sealed record FailureReportResult(FailureReportOutcome Outcome, FailureReportResponse? Report = null, string? Message = null);
