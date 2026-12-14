namespace TecNM.Api.Modules.Backups;

public sealed class DailyBackupHostedService(
    DatabaseBackupService backupService,
    TimeProvider clock,
    ILogger<DailyBackupHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var nextRunUtc = backupService.GetNextScheduledRunUtc();
                var delay = nextRunUtc - clock.GetUtcNow();
                if (delay > TimeSpan.Zero)
                {
                    logger.LogInformation(
                        "Próximo respaldo automático programado para {NextRunUtc:O} (zona horaria {Tz}).",
                        nextRunUtc, backupService.ResolveInstitutionalTimeZone().Id);
                    await Task.Delay(delay, stoppingToken);
                }

                var (ok, busy, data, error) = await backupService.RunBackupAsync(
                    "Automático", "system:scheduler", "127.0.0.1", stoppingToken);

                if (ok && data is not null)
                    logger.LogInformation("Respaldo automático diario exitoso: {FileName} ({Size}).",
                        data.Backup.FileName, data.Backup.SizeLabel);
                else if (busy)
                    logger.LogWarning("Respaldo automático omitido porque había otro respaldo en curso.");
                else
                    logger.LogError("Respaldo automático falló: {Error}", error);

                // Evita doble disparo en el mismo minuto 23:59
                await Task.Delay(TimeSpan.FromSeconds(65), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error en el programador de respaldos diarios; reintentando en 5 minutos.");
                try
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }
}
