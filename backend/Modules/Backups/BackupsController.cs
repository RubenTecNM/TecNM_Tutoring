using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace TecNM.Api.Modules.Backups;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/backups")]
public sealed class BackupsController(DatabaseBackupService backupService) : ControllerBase
{
    private string ActorEmail => User.FindFirst(JwtRegisteredClaimNames.Email)?.Value ?? "admin@tecnm.mx";
    private string ActorIp => HttpContext.Connection.RemoteIpAddress?.ToString() ?? "0.0.0.0";

    [HttpGet]
    public async Task<IActionResult> GetOverview(CancellationToken cancellationToken) =>
        Ok(await backupService.GetOverviewAsync(cancellationToken));

    [HttpPost("run")]
    public async Task<IActionResult> RunManualBackup(CancellationToken cancellationToken)
    {
        var (ok, busy, data, error) = await backupService.RunBackupAsync("Manual", ActorEmail, ActorIp, cancellationToken);
        if (busy)
            return Conflict(new { message = error });
        if (!ok || data is null)
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = error ?? "No se pudo generar el respaldo." });
        return Ok(data);
    }

    [HttpGet("{fileName}/download")]
    public async Task<IActionResult> Download(string fileName, CancellationToken cancellationToken)
    {
        var (found, fullPath, error) = await backupService.ResolveDownloadAsync(fileName, ActorEmail, ActorIp, cancellationToken);
        if (!found || string.IsNullOrWhiteSpace(fullPath))
            return NotFound(new { message = error ?? "Respaldo no encontrado." });

        return PhysicalFile(fullPath, "application/octet-stream", fileName);
    }
}
