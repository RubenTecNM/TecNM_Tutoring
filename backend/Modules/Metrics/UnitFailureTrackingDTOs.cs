namespace TecNM.Api.Modules.Metrics;

public sealed record UnitFailureCapture(string? ClaveMateria, string? Grupo, decimal?[]? Units);
public sealed record SaveUnitFailureTrackingRequest(int PeriodoId, int Version, string? Comments, UnitFailureCapture?[]? Rows);
public sealed record UnitFailureRow(Guid Id, string ClaveMateria, string SubjectName, string Grupo,
    string DocenteClave, string TeacherName, decimal?[] Units, decimal? AverageFailure);
public sealed record UnitFailureComment(string DocenteClave, string TeacherName, string Text);
public sealed record UnitFailureResponse(int PeriodoId, string PeriodLabel, int Version, string Comments,
    IReadOnlyList<UnitFailureRow> Rows, IReadOnlyList<UnitFailureComment> TeacherComments,
    decimal? AverageFailure, DateTimeOffset? UpdatedAt);
public enum UnitFailureSaveOutcome { Saved, Invalid, Conflict }
public sealed record UnitFailureSaveResult(UnitFailureSaveOutcome Outcome, UnitFailureResponse? Tracking = null,
    string? Message = null);

internal sealed record StoredUnitFailureRow(Guid Id, string SubjectKey, string Group, decimal?[] Units);
