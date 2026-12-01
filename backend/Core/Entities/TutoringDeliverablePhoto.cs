namespace TecNM.Api.Core.Entities;

public sealed class TutoringDeliverablePhoto
{
    public Guid Id { get; init; }
    public Guid DeliverableId { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public required string ContentHash { get; init; }
    public required byte[] Content { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public required string CreatedBy { get; init; }
    public required string CreatedIp { get; init; }
    public bool IsDeleted { get; init; }
}
