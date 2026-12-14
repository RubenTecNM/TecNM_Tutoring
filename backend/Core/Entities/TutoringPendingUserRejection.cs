namespace TecNM.Api.Core.Entities;

public sealed class TutoringPendingUserRejection
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public required string Email { get; init; }
    public required string FullName { get; init; }
    public required string Reason { get; init; }
    public DateTimeOffset RejectedAt { get; init; }
    public required string RejectedBy { get; init; }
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
}
