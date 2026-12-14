using System.IO.Compression;
using System.Xml.Linq;

namespace TecNM.Api.Modules.Compliance;

internal static class OfficeTemplatePackage
{
    internal static async Task<MemoryStream?> OpenAsync(IWebHostEnvironment environment, IConfiguration configuration,
        string template, CancellationToken cancellationToken)
    {
        var directory = configuration["Compliance:TemplatesPath"]
            ?? Path.Combine(environment.ContentRootPath, "..", "docs", "formats", "templates");
        var path = Path.Combine(directory, template);
        if (!File.Exists(path))
            return null;

        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var output = new MemoryStream();
        try
        {
            await input.CopyToAsync(output, cancellationToken);
            return output;
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    internal static XDocument ReadXml(ZipArchive archive, string path)
    {
        var entry = archive.GetEntry(path) ?? throw new InvalidDataException($"Falta {path} en la plantilla.");
        using var stream = entry.Open();
        return XDocument.Load(stream, LoadOptions.PreserveWhitespace);
    }

    internal static void WriteXml(ZipArchive archive, string path, XDocument document)
    {
        archive.GetEntry(path)?.Delete();
        using var stream = archive.CreateEntry(path).Open();
        document.Save(stream, SaveOptions.DisableFormatting);
    }
}
