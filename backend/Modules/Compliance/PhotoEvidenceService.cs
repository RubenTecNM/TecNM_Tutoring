using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Compliance;

public sealed record DeliverablePhoto(Guid Id, string FileName);
public sealed record DeliverablePhotoContent(byte[] Content, string ContentType);
internal sealed record PhotoUploadResult(DeliverableSaveOutcome? Error, IReadOnlyList<TutoringDeliverablePhoto> Photos);

public sealed class PhotoEvidenceService(TecNMDbContext tutoring)
{
    public const int MaxRequestBytes = 55 * 1024 * 1024;
    public const int MaxFormBytes = 3 * 1024 * 1024;
    internal const int MaxPhotoCount = 10;
    internal const string TabKey = "informe_final_tutores";
    private const int MaxPhotoBytes = 5 * 1024 * 1024;

    public Task<List<DeliverablePhoto>> ListAsync(Guid taskId, CancellationToken cancellationToken) =>
        Photos(taskId).OrderBy(photo => photo.CreatedAt).ThenBy(photo => photo.Id)
            .Select(photo => new DeliverablePhoto(photo.Id, photo.FileName)).ToListAsync(cancellationToken);

    public Task<DeliverablePhotoContent?> ReadAsync(Guid taskId, Guid evidenceId, string? teacherKey,
        CancellationToken cancellationToken)
    {
        var tasks = tutoring.Deliverables.AsNoTracking().Where(task => task.Id == taskId
            && task.ReportType == FollowUpWorkbook.FinalReportType && !task.IsDeleted
            && (teacherKey == null || task.TeacherKey == teacherKey));
        return Photos(taskId).Where(photo => photo.Id == evidenceId && tasks.Any())
            .Select(photo => new DeliverablePhotoContent(photo.Content, photo.ContentType))
            .SingleOrDefaultAsync(cancellationToken);
    }

    internal async Task<HashSet<string>> ReadHashesAsync(Guid taskId, CancellationToken cancellationToken) =>
        (await Photos(taskId).Select(photo => photo.ContentHash).ToListAsync(cancellationToken)).ToHashSet();

    internal async Task<bool> IncludesAsync(Guid taskId, IReadOnlyList<TutoringDeliverablePhoto> photos,
        CancellationToken cancellationToken)
    {
        if (photos.Count == 0)
            return true;

        var hashes = await ReadHashesAsync(taskId, cancellationToken);
        return photos.All(photo => hashes.Contains(photo.ContentHash));
    }

    internal void Add(IReadOnlyList<TutoringDeliverablePhoto> photos) => tutoring.DeliverablePhotos.AddRange(photos);

    internal static async Task<PhotoUploadResult> PrepareAsync(Guid taskId, IReadOnlyList<IFormFile> files,
        string email, string ip, CancellationToken cancellationToken)
    {
        if (files.Count > MaxPhotoCount)
            return new(DeliverableSaveOutcome.EvidenceCount, []);
        if (files.Any(file => file.Length > MaxPhotoBytes))
            return new(DeliverableSaveOutcome.EvidenceSize, []);

        var photos = new Dictionary<string, TutoringDeliverablePhoto>();
        foreach (var file in files)
        {
            var content = new byte[(int)file.Length];
            await using var stream = file.OpenReadStream();
            await stream.ReadExactlyAsync(content, cancellationToken);
            var detected = DetectContentType(content);
            if (detected is null || !string.Equals(file.ContentType, detected, StringComparison.OrdinalIgnoreCase))
                return new(DeliverableSaveOutcome.EvidenceType, []);

            var hash = Convert.ToHexString(SHA256.HashData(content));
            if (photos.ContainsKey(hash))
                continue;

            photos.Add(hash, new TutoringDeliverablePhoto
            {
                Id = Guid.NewGuid(),
                DeliverableId = taskId,
                FileName = SafeFileName(file.FileName),
                ContentHash = hash,
                ContentType = detected,
                Content = content,
                CreatedBy = email,
                CreatedIp = ip
            });
        }

        return new(null, photos.Values.ToArray());
    }

    private IQueryable<TutoringDeliverablePhoto> Photos(Guid taskId) =>
        tutoring.DeliverablePhotos.AsNoTracking().Where(photo => photo.DeliverableId == taskId && !photo.IsDeleted);

    private static string SafeFileName(string name)
    {
        var safe = string.Concat(Path.GetFileName(name.Replace('\\', '/')).Where(character => !char.IsControl(character))).Trim();
        return safe.Length == 0 ? "Evidencia" : safe[..Math.Min(safe.Length, 255)];
    }

    private static string? DetectContentType(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
            return "image/jpeg";
        if (content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
            return "image/png";
        if (content.Length >= 16 && content.StartsWith("RIFF"u8) && content[8..].StartsWith("WEBP"u8)
            && (content[12..].StartsWith("VP8 "u8) || content[12..].StartsWith("VP8L"u8) || content[12..].StartsWith("VP8X"u8)))
            return "image/webp";

        return null;
    }
}
