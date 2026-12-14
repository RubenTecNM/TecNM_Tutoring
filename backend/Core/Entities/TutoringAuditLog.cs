namespace TecNM.Api.Core.Entities;

public sealed class TutoringAuditLog
{
    public long Id { get; set; }
    public string TableName { get; set; } = "";
    public string RecordId { get; set; } = "";
    public string Action { get; set; } = "INSERT";
    public string Actor { get; set; } = "";
    public DateTimeOffset ChangedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? OldData { get; set; }
    public string? NewData { get; set; }
    public string[]? ChangedFields { get; set; }
}
