using System.Text.Json;

namespace TecNM.Api.Core.Entities;

public sealed class TutoringUnitFailureTracking
{
    public Guid Id { get; init; }
    public int PeriodId { get; init; }
    public required string TeacherKey { get; init; }
    public JsonElement RowsPayload { get; set; }
    public required string Comments { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public required string CreatedBy { get; init; }
    public required string CreatedIp { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public string? UpdatedBy { get; set; }
    public string? UpdatedIp { get; set; }
    public bool IsDeleted { get; init; }
    public uint RowVersion { get; set; }
}
