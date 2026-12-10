namespace TecNM.Api.Core.Entities;

public sealed class AcademicPeriod
{
    public int Id { get; init; }
    public required string Label { get; init; }
    public string ShortName { get; init; } = "";
    public bool IsActive { get; init; } = true;
    public bool IsDeleted { get; init; }
}
