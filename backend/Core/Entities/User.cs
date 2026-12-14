namespace TecNM.Api.Core.Entities;

public sealed class User
{
    public Guid Id { get; set; }
    public Guid? ExternalId { get; set; }
    public required string Username { get; set; }
    public required string Email { get; set; }
    public string? Password { get; set; }
    public required string Name { get; set; }
    public required string Role { get; set; }
    public string? DocenteClave { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public byte[]? SignatureImage { get; set; }
    public string? SignatureContentType { get; set; }
    public DateTimeOffset? SignatureUpdatedAt { get; set; }
}
