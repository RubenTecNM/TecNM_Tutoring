namespace TecNM.Api.Core.Entities;

public sealed class TutoringGroupSubject
{
    public Guid Id { get; init; }
    public Guid AssignmentId { get; init; }
    public short SubjectOrder { get; set; }
    public required string SubjectCode { get; set; }
    public required string SubjectName { get; set; }
    public required string TeacherName { get; set; }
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
}
