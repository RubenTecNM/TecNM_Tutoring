namespace TecNM.Api.Core.Entities;

public sealed class TutoringReferral
{
    public Guid Id { get; init; }
    public Guid? RequestId { get; init; }
    public int PeriodId { get; init; }
    public required string EnrollmentNumber { get; set; }
    public required string TutorKey { get; init; }
    public required string DetectionSource { get; set; }
    public string? DetectedByTeacherName { get; set; }
    public required string SupportArea { get; set; }
    public required string ReferralReason { get; set; }
    public string? Observations { get; set; }
    public string? CoordinatorNotes { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public required string CreatedBy { get; init; }
    public required string CreatedIp { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public string? UpdatedBy { get; set; }
    public string? UpdatedIp { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
    public string? DeletedIp { get; set; }
    public uint Version { get; set; }
}
