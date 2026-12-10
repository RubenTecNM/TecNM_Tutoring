namespace TecNM.Api.Core.Entities;

public sealed class TutoringStudent
{
    public required string Matricula { get; init; }
    public required string FirstName { get; set; }
    public string LastNames { get; set; } = "";
    public string? Sex { get; set; }
    public string? Email { get; set; }
    public int? CareerId { get; set; }
    public short? Semester { get; set; }
    public string Status { get; set; } = "Activo";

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

    public string FullName => string.IsNullOrWhiteSpace(LastNames)
        ? FirstName
        : $"{FirstName} {LastNames}".Trim();
}
