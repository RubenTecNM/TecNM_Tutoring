using System.Text.Json;

namespace TecNM.Api.Core.Entities;

public sealed class TutoringDeliverySchedule
{
    public int PeriodId { get; init; }
    public JsonElement DaysPayload { get; set; }
    public required string CreatedBy { get; init; }
    public required string CreatedIp { get; init; }
    public string? UpdatedBy { get; set; }
    public string? UpdatedIp { get; set; }
    public bool IsDeleted { get; init; }
    public uint Version { get; set; }
}
