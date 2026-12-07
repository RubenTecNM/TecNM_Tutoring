namespace TecNM.Api.Core.Entities;

public sealed class TutoringGroupAssignment
{
    public Guid Id { get; init; }
    public int PeriodId { get; init; }
    public required string TeacherKey { get; init; }
    public int? CareerId { get; set; }
    public required string CareerName { get; set; }
    public short Semester { get; set; }
    public required string Group { get; init; }
    public string? Shift { get; set; }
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
