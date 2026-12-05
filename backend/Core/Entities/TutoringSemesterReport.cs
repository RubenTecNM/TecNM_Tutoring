using System.Text.Json;

namespace TecNM.Api.Core.Entities;

public sealed class TutoringSemesterReport
{
    public int PeriodId { get; init; }
    public JsonElement TabsPayload { get; set; }
    public JsonElement? ClosurePayload { get; set; }
    public DateTimeOffset? FinalizedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public required string CreatedBy { get; init; }
    public required string CreatedIp { get; init; }
    public string? UpdatedBy { get; set; }
    public string? UpdatedIp { get; set; }
    public bool IsDeleted { get; init; }
    public uint RowVersion { get; set; }
}
