using System.ComponentModel;
using System.Diagnostics;

namespace TecNM.Api.Modules.Compliance;

public sealed class CompliancePdfPreview(ILogger<CompliancePdfPreview> logger) : IDisposable
{
    private readonly SemaphoreSlim slots = new(2);

    public async Task<byte[]?> ConvertAsync(ComplianceDocument document, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            await slots.WaitAsync(deadline.Token);
            try
            {
                return await RenderAsync(document, deadline.Token);
            }
            finally
            {
                slots.Release();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Se agotó el tiempo para generar la vista previa de cumplimiento.");
            return null;
        }
        catch (Exception error) when (error is IOException or Win32Exception or UnauthorizedAccessException)
        {
            logger.LogWarning(error, "No se pudo generar la vista previa de cumplimiento.");
            return null;
        }
    }

    private async Task<byte[]?> RenderAsync(ComplianceDocument document, CancellationToken cancellationToken)
    {
        var directory = Directory.CreateTempSubdirectory("tecnm-preview-");
        try
        {
            var source = Path.Combine(directory.FullName, "captura" + Path.GetExtension(document.FileName));
            await File.WriteAllBytesAsync(source, document.Content, cancellationToken);
            var profile = new Uri(Path.Combine(directory.FullName, "profile")).AbsoluteUri;
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo("soffice")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    ArgumentList = { $"-env:UserInstallation={profile}", "--headless", "--norestore",
                        "--convert-to", "pdf", "--outdir", directory.FullName, source }
                }
            };
            process.Start();
            var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            try
            {
                await process.WaitForExitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException) when (process.HasExited) { }
                await process.WaitForExitAsync();
                throw;
            }
            finally
            {
                await Task.WhenAll(stdout, stderr);
            }

            var pdf = Path.Combine(directory.FullName, "captura.pdf");
            if (process.ExitCode != 0 || !File.Exists(pdf))
            {
                logger.LogWarning("La conversión a PDF terminó sin archivo (código {ExitCode}).", process.ExitCode);
                return null;
            }
            return await File.ReadAllBytesAsync(pdf, cancellationToken);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    public void Dispose() => slots.Dispose();
}
