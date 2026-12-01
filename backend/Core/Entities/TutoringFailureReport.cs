namespace TecNM.Api.Core.Entities;

public sealed class TutoringFailureReport
{
    public Guid Id { get; init; }
    public int PeriodId { get; init; }
    public required string TeacherKey { get; init; }
    public required string SubjectKey { get; init; }
    public required string Group { get; init; }
    public short ReportingMonth { get; init; }
    public int TotalStudents { get; init; }
    public int FailedStudents { get; init; }
    public decimal FailurePercentage { get; init; }
    public string? FailedUnits { get; init; }
    public required string RiskLevel { get; init; }
    public string? PreventiveActions { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public required string CreatedBy { get; init; }
    public required string CreatedIp { get; init; }
    public bool IsDeleted { get; init; }
}
