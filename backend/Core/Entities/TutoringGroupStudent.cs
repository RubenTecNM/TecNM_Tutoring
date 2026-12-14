namespace TecNM.Api.Core.Entities;

public sealed class TutoringGroupStudent
{
    public Guid Id { get; init; }
    public Guid AssignmentId { get; init; }
    public int ListNumber { get; set; }
    public required string Matricula { get; set; }
    public required string FullName { get; set; }
    public string FirstNames { get; set; } = "";
    public string PaternalLastName { get; set; } = "";
    public string MaternalLastName { get; set; } = "";
    public bool IsRepeatingSemester { get; set; }
    public string? Sex { get; set; }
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
