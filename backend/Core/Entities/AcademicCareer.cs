namespace TecNM.Api.Core.Entities;

public sealed class AcademicCareer
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public string? ShortName { get; init; }
    public bool IsActive { get; init; }
    public bool IsDeleted { get; init; }
}
