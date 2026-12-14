using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Backups;

public sealed partial class DatabaseBackupService(
    IConfiguration configuration,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<DatabaseBackupService> logger)
{
    public const string AuditTableName = "database_backups";
    private const int ScheduledHour = 23;
    private const int ScheduledMinute = 59;

    private readonly SemaphoreSlim _runGate = new(1, 1);

    [GeneratedRegex(@"^tecnm_tutoring_\d{8}_\d{6}\.dump$", RegexOptions.CultureInvariant)]
    private static partial Regex ValidBackupFileNameRegex();

    public string BackupDirectory =>
        string.IsNullOrWhiteSpace(configuration["Backups:Directory"])
            ? Path.Combine(AppContext.BaseDirectory, "backups")
            : configuration["Backups:Directory"]!.Trim();

    public int RetentionDays => Math.Clamp(configuration.GetValue<int?>("Backups:RetentionDays") ?? 15, 1, 365);

    public bool IsRunning => _runGate.CurrentCount == 0;

    public TimeZoneInfo ResolveInstitutionalTimeZone()
    {
        var configured = configuration["Backups:TimeZone"]?.Trim();
        string[] candidates = string.IsNullOrWhiteSpace(configured)
            ? ["America/Monterrey", "America/Mexico_City", "Central Standard Time (Mexico)"]
            : [configured, "America/Monterrey", "America/Mexico_City", "Central Standard Time (Mexico)"];

        foreach (var id in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        return TimeZoneInfo.Local;
    }

    public DateTimeOffset GetNextScheduledRunUtc()
    {
        var tz = ResolveInstitutionalTimeZone();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, tz);

        var targetLocal = new DateTime(
            localNow.Year, localNow.Month, localNow.Day,
            ScheduledHour, ScheduledMinute, 0, DateTimeKind.Unspecified);

        if (targetLocal <= localNow)
            targetLocal = targetLocal.AddDays(1);

        var targetUtc = TimeZoneInfo.ConvertTimeToUtc(targetLocal, tz);
        return new DateTimeOffset(targetUtc, TimeSpan.Zero);
    }

    public async Task<BackupOverviewResponse> GetOverviewAsync(CancellationToken cancellationToken)
    {
        var tz = ResolveInstitutionalTimeZone();
        var backups = await ListBackupsAsync(cancellationToken);
        return new BackupOverviewResponse(
            ScheduleLabel: "Diario a las 11:59 p.m. (23:59)",
            TimeZoneId: tz.Id,
            NextScheduledRunAt: GetNextScheduledRunUtc(),
            RetentionDays: RetentionDays,
            Directory: BackupDirectory,
            IsRunning: IsRunning,
            LastSuccessfulBackup: backups.FirstOrDefault(),
            Backups: backups);
    }

    public async Task<IReadOnlyList<BackupItemResponse>> ListBackupsAsync(CancellationToken cancellationToken)
    {
        var dir = BackupDirectory;
        if (!Directory.Exists(dir))
            return [];

        var files = new DirectoryInfo(dir)
            .EnumerateFiles("tecnm_tutoring_*.dump", SearchOption.TopDirectoryOnly)
            .Where(f => ValidBackupFileNameRegex().IsMatch(f.Name))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ThenByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (files.Count == 0)
            return [];

        var fileNames = files.Select(f => f.Name).ToArray();
        var auditMeta = await LoadAuditMetadataAsync(fileNames, cancellationToken);

        return files.Select(f =>
        {
            auditMeta.TryGetValue(f.Name, out var meta);
            return new BackupItemResponse(
                FileName: f.Name,
                CreatedAt: new DateTimeOffset(DateTime.SpecifyKind(f.LastWriteTimeUtc, DateTimeKind.Utc)),
                SizeBytes: f.Length,
                SizeLabel: FormatSize(f.Length),
                TriggerType: meta?.TriggerType ?? "Manual",
                CreatedBy: meta?.Actor ?? "Sistema",
                Verified: meta?.Verified ?? true,
                DurationMs: meta?.DurationMs);
        }).ToArray();
    }

    public async Task<(bool Ok, bool Busy, BackupRunResponse? Data, string? Error)> RunBackupAsync(
        string triggerType,
        string actor,
        string actorIp,
        CancellationToken cancellationToken)
    {
        if (!await _runGate.WaitAsync(0, cancellationToken))
        {
            return (false, true, null, "Ya existe un respaldo en ejecución. Espera a que concluya antes de iniciar otro.");
        }

        var sw = Stopwatch.StartNew();
        var tz = ResolveInstitutionalTimeZone();
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(clock.GetUtcNow().UtcDateTime, tz);
        var fileName = $"tecnm_tutoring_{localNow:yyyyMMdd_HHmmss}.dump";
        var dir = BackupDirectory;
        Directory.CreateDirectory(dir);

        var finalPath = Path.Combine(dir, fileName);
        var tempPath = Path.Combine(dir, $".{fileName}.tmp");

        try
        {
            var connString = configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connString))
                return (false, false, null, "No se encontró la cadena de conexión DefaultConnection.");

            var csb = new NpgsqlConnectionStringBuilder(connString);
            if (string.IsNullOrWhiteSpace(csb.Host) || string.IsNullOrWhiteSpace(csb.Database) || string.IsNullOrWhiteSpace(csb.Username))
                return (false, false, null, "La cadena de conexión no contiene host, base de datos o usuario válidos.");

            var dumpResult = await RunProcessAsync(
                "pg_dump",
                [
                    "-h", csb.Host,
                    "-p", csb.Port.ToString(CultureInfo.InvariantCulture),
                    "-U", csb.Username,
                    "-d", csb.Database,
                    "-Fc",
                    "-Z", "6",
                    "--no-owner",
                    "--no-privileges",
                    "-f", tempPath
                ],
                csb.Password,
                cancellationToken);

            if (dumpResult.ExitCode != 0)
            {
                logger.LogError("pg_dump falló (exit {ExitCode}) para {FileName}: {Stderr}",
                    dumpResult.ExitCode, fileName, SanitizeError(dumpResult.StdErr));
                await WriteAuditAsync(fileName, "INSERT", actor, new
                {
                    @event = "failed",
                    trigger = triggerType,
                    verified = false,
                    durationMs = sw.ElapsedMilliseconds,
                    ip = actorIp,
                    error = SanitizeError(dumpResult.StdErr)
                }, cancellationToken);
                return (false, false, null, $"Error al generar el respaldo con pg_dump: {SanitizeError(dumpResult.StdErr)}");
            }

            var verifyResult = await RunProcessAsync(
                "pg_restore",
                ["--list", tempPath],
                password: null,
                cancellationToken);

            if (verifyResult.ExitCode != 0 || string.IsNullOrWhiteSpace(verifyResult.StdOut))
            {
                logger.LogError("pg_restore --list falló (exit {ExitCode}) para {FileName}: {Stderr}",
                    verifyResult.ExitCode, fileName, SanitizeError(verifyResult.StdErr));
                await WriteAuditAsync(fileName, "INSERT", actor, new
                {
                    @event = "verify_failed",
                    trigger = triggerType,
                    verified = false,
                    durationMs = sw.ElapsedMilliseconds,
                    ip = actorIp,
                    error = SanitizeError(verifyResult.StdErr)
                }, cancellationToken);
                return (false, false, null, "El respaldo se generó pero falló la verificación de integridad (pg_restore --list).");
            }

            File.Move(tempPath, finalPath, overwrite: true);
            sw.Stop();

            var fileInfo = new FileInfo(finalPath);
            var pruned = await PruneExpiredBackupsAsync(dir, fileName, actor, cancellationToken);

            await WriteAuditAsync(fileName, "INSERT", actor, new
            {
                @event = "created",
                trigger = triggerType,
                sizeBytes = fileInfo.Length,
                durationMs = sw.ElapsedMilliseconds,
                verified = true,
                prunedCount = pruned,
                ip = actorIp
            }, cancellationToken);

            logger.LogInformation(
                "Respaldo {Trigger} completado: {FileName} ({Size}, {DurationMs} ms, purgados: {Pruned})",
                triggerType, fileName, FormatSize(fileInfo.Length), sw.ElapsedMilliseconds, pruned);

            var item = new BackupItemResponse(
                FileName: fileName,
                CreatedAt: new DateTimeOffset(DateTime.SpecifyKind(fileInfo.LastWriteTimeUtc, DateTimeKind.Utc)),
                SizeBytes: fileInfo.Length,
                SizeLabel: FormatSize(fileInfo.Length),
                TriggerType: triggerType,
                CreatedBy: actor,
                Verified: true,
                DurationMs: sw.ElapsedMilliseconds);

            var msg = $"Respaldo {triggerType.ToLowerInvariant()} generado y verificado ({item.SizeLabel}).";
            if (pruned > 0)
                msg += $" Se eliminaron {pruned} respaldo(s) anteriores por retención ({RetentionDays} días).";

            return (true, false, new BackupRunResponse(item, pruned, msg), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Error inesperado al ejecutar respaldo {FileName}", fileName);
            return (false, false, null, $"No se pudo ejecutar el respaldo: {ex.Message}");
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* noop */ }
            }
            _runGate.Release();
        }
    }

    public async Task<(bool Found, string? FullPath, string? Error)> ResolveDownloadAsync(
        string fileName, string actor, string actorIp, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(fileName) || !ValidBackupFileNameRegex().IsMatch(fileName))
            return (false, null, "Nombre de archivo de respaldo inválido.");

        var rootFull = Path.GetFullPath(BackupDirectory);
        var targetFull = Path.GetFullPath(Path.Combine(rootFull, fileName));
        if (!targetFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            return (false, null, "Ruta de respaldo no permitida.");

        if (!File.Exists(targetFull))
            return (false, null, "El archivo de respaldo solicitado no existe.");

        await WriteAuditAsync(fileName, "UPDATE", actor, new
        {
            @event = "downloaded",
            ip = actorIp
        }, cancellationToken);

        return (true, targetFull, null);
    }

    private async Task<int> PruneExpiredBackupsAsync(
        string dir, string keepFileName, string actor, CancellationToken cancellationToken)
    {
        var cutoff = clock.GetUtcNow().UtcDateTime.AddDays(-RetentionDays);
        var pruned = 0;

        foreach (var file in new DirectoryInfo(dir).EnumerateFiles("tecnm_tutoring_*.dump", SearchOption.TopDirectoryOnly))
        {
            if (string.Equals(file.Name, keepFileName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!ValidBackupFileNameRegex().IsMatch(file.Name))
                continue;
            if (file.LastWriteTimeUtc >= cutoff)
                continue;

            try
            {
                file.Delete();
                pruned++;
                await WriteAuditAsync(file.Name, "DELETE", actor, new
                {
                    @event = "pruned_retention",
                    retentionDays = RetentionDays
                }, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No se pudo purgar respaldo expirado {FileName}", file.Name);
            }
        }

        return pruned;
    }

    private async Task<Dictionary<string, BackupAuditMeta>> LoadAuditMetadataAsync(
        string[] fileNames, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, BackupAuditMeta>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TecNMDbContext>();
            var rows = await db.AuditLogs.AsNoTracking()
                .Where(a => a.TableName == AuditTableName && a.Action == "INSERT" && fileNames.Contains(a.RecordId))
                .OrderByDescending(a => a.ChangedAt)
                .ToListAsync(cancellationToken);

            foreach (var row in rows)
            {
                if (result.ContainsKey(row.RecordId))
                    continue;

                var trigger = "Manual";
                var verified = true;
                long? durationMs = null;

                if (!string.IsNullOrWhiteSpace(row.NewData))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(row.NewData);
                        if (doc.RootElement.TryGetProperty("trigger", out var trigEl) && trigEl.ValueKind == JsonValueKind.String)
                            trigger = trigEl.GetString() ?? "Manual";
                        if (doc.RootElement.TryGetProperty("verified", out var verEl) && (verEl.ValueKind == JsonValueKind.True || verEl.ValueKind == JsonValueKind.False))
                            verified = verEl.GetBoolean();
                        if (doc.RootElement.TryGetProperty("durationMs", out var durEl) && durEl.TryGetInt64(out var dur))
                            durationMs = dur;
                    }
                    catch { /* ignore malformed metadata */ }
                }

                result[row.RecordId] = new BackupAuditMeta(trigger, row.Actor, verified, durationMs);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo leer metadatos de respaldos en tutoring_audit_log.");
        }

        return result;
    }

    private async Task WriteAuditAsync(
        string recordId, string action, string actor, object payload, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TecNMDbContext>();
            db.AuditLogs.Add(new TutoringAuditLog
            {
                TableName = AuditTableName,
                RecordId = recordId,
                Action = action,
                Actor = actor,
                ChangedAt = clock.GetUtcNow(),
                NewData = JsonSerializer.Serialize(payload),
                ChangedFields = ["backup"]
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo registrar auditoría de respaldo para {RecordId}", recordId);
        }
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> args,
        string? password,
        CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        foreach (var arg in args)
            process.StartInfo.ArgumentList.Add(arg);

        if (!string.IsNullOrEmpty(password))
            process.StartInfo.Environment["PGPASSWORD"] = password;

        process.Start();
        var stdOutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stdErrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        return (process.ExitCode, await stdOutTask, await stdErrTask);
    }

    private static string SanitizeError(string stderr)
    {
        var clean = string.Join(' ', (stderr ?? "").Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return clean.Length > 280 ? clean[..280] + "..." : clean;
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F2} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }

    private sealed record BackupAuditMeta(string TriggerType, string Actor, bool Verified, long? DurationMs);
}
