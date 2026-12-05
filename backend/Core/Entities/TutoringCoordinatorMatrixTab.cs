using System.Text.Json;

namespace TecNM.Api.Core.Entities;

public sealed class TutoringCoordinatorMatrixTab
{
    public int PeriodId { get; init; }
    public required string TabKey { get; init; }
    public JsonElement Payload { get; set; }
    public bool IsCompleted { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public required string CreatedBy { get; init; }
    public required string CreatedIp { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public string? UpdatedBy { get; set; }
    public string? UpdatedIp { get; set; }
    public bool IsDeleted { get; init; }
}
