namespace TecNM.Api.Modules.Backups;

public sealed record BackupItemResponse(
    string FileName,
    DateTimeOffset CreatedAt,
    long SizeBytes,
    string SizeLabel,
    string TriggerType,
    string CreatedBy,
    bool Verified,
    long? DurationMs);

public sealed record BackupOverviewResponse(
    string ScheduleLabel,
    string TimeZoneId,
    DateTimeOffset NextScheduledRunAt,
    int RetentionDays,
    string Directory,
    bool IsRunning,
    BackupItemResponse? LastSuccessfulBackup,
    IReadOnlyList<BackupItemResponse> Backups);

public sealed record BackupRunResponse(
    BackupItemResponse Backup,
    int PrunedCount,
    string Message);
