using System.Text.Json;

namespace TecNM.Api.Core.Entities;

public sealed class TutoringDeliverable
{
    public required string CreatedBy { get; init; }
    public required string CreatedIp { get; init; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewedBy { get; set; }
    public string? ReviewedIp { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? VerifiedBy { get; set; }
    public string? VerifiedIp { get; set; }
    public string? VerificationNotes { get; set; }
    public DateTimeOffset? CoordinatorSignedAt { get; set; }
    public string? CoordinatorSignedBy { get; set; }
    public string? CoordinatorSignedIp { get; set; }
    public Guid Id { get; init; }
    public required string TeacherKey { get; init; }
    public int PeriodId { get; init; }
    public required string ReportType { get; init; }
    public short ReportingMonth { get; init; }
    public required string Status { get; set; }
    public int DelayDays { get; set; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public string? UpdatedBy { get; set; }
    public string? UpdatedIp { get; set; }
    public JsonElement FormPayload { get; set; }
    public uint Version { get; set; }
    public bool IsDeleted { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
    public string? DeletedIp { get; set; }
}
