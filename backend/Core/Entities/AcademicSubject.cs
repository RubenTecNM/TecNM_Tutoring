namespace TecNM.Api.Core.Entities;

public sealed class AcademicSubject
{
    public required string Key { get; init; }
    public required string OfficialCode { get; init; }
    public required string Name { get; init; }
    public bool IsDeleted { get; init; }
}
