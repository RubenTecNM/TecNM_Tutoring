using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using static TecNM.Api.Modules.Compliance.OfficeTemplatePackage;

namespace TecNM.Api.Modules.Compliance;

internal static class WordTemplateDocument
{
    internal static readonly XNamespace Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace Picture = "http://schemas.openxmlformats.org/drawingml/2006/picture";
    private static readonly XNamespace WordDrawing = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private static readonly XNamespace OfficeRelations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace PackageRelations = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";

    internal static XElement FindParagraph(XElement body, string prefix) =>
        body.Elements(Word + "p").Single(paragraph =>
            string.Concat(paragraph.Descendants(Word + "t").Select(text => text.Value))
                .StartsWith(prefix, StringComparison.Ordinal));

    internal static XElement NextParagraph(XElement paragraph) => paragraph.ElementsAfterSelf(Word + "p").First();

    internal static void SetText(XElement paragraph, string text)
    {
        var runs = paragraph.Elements(Word + "r").ToArray();
        var style = runs.FirstOrDefault()?.Element(Word + "rPr");
        foreach (var run in runs)
            run.Remove();
        if (text.Length == 0)
            return;

        var replacement = new XElement(Word + "r");
        if (style is not null)
            replacement.Add(new XElement(style));

        var lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (index > 0)
                replacement.Add(new XElement(Word + "br"));
            var clean = new StringBuilder(lines[index].Length);
            foreach (var rune in lines[index].EnumerateRunes())
            {
                if (!rune.IsBmp || XmlConvert.IsXmlChar((char)rune.Value))
                    clean.Append(rune.ToString());
            }
            replacement.Add(new XElement(Word + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), clean.ToString()));
        }
        paragraph.Add(replacement);
    }

    internal static JsonElement Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    internal static string Text(JsonElement element, string name) =>
        Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() ?? "" : "";

    internal static JsonElement[] Rows(JsonElement form, string key) =>
        Property(form, key) is { ValueKind: JsonValueKind.Array } rows ? rows.EnumerateArray().ToArray() : [];

    internal static string NumberText(JsonElement form, string key) =>
        Property(form, key) is { ValueKind: JsonValueKind.Number } value ? value.GetRawText() : "";

    internal static void WriteSignature(ZipArchive archive, XDocument document,
        XElement confirmation, XElement imageParagraph, JsonElement form, string? fallbackDataUrl = null)
    {
        if (Property(form, "tutorSignatureConfirmed").ValueKind != JsonValueKind.True)
            return;

        SetText(confirmation, "Firma del tutor confirmada.");
        var dataUrl = Text(form, "signatureDataUrl");
        if (string.IsNullOrWhiteSpace(dataUrl))
            dataUrl = fallbackDataUrl ?? "";
        if (string.IsNullOrWhiteSpace(dataUrl))
            return;

        var image = ReadSignature(dataUrl);
        if (image is null)
            SetText(imageParagraph, "La imagen de firma está disponible en la captura de la aplicación.");
        else
            AddSignature(archive, document, imageParagraph, image, "rIdTutoringSignature", "firma-tutor", "Firma del tutor");
    }

    internal static void WriteCoordinatorSignature(ZipArchive archive, XDocument document,
        XElement anchor, string? coordinatorName, string? dataUrl)
    {
        if (string.IsNullOrWhiteSpace(dataUrl))
            return;

        var image = ReadSignature(dataUrl);
        if (image is null)
            return;

        var confirmation = new XElement(Word + "p");
        var imageParagraph = new XElement(Word + "p");
        anchor.AddAfterSelf(confirmation, imageParagraph);
        var label = string.IsNullOrWhiteSpace(coordinatorName)
            ? "Autorizado y firmado por Coordinación de Tutorías."
            : $"Autorizado y firmado por Coordinación: {coordinatorName}";
        SetText(confirmation, label);
        AddSignature(archive, document, imageParagraph, image, "rIdCoordinatorSignature", "firma-coordinador", "Firma del Coordinador");
    }

    internal sealed record SignatureImage(byte[] Bytes, string Extension, int Width, int Height);

    internal static SignatureImage? ReadSignature(string dataUrl)
    {
        var comma = dataUrl.IndexOf(',');
        if (comma < 0 || dataUrl.Length > 3 * 1024 * 1024)
            return null;

        var header = dataUrl[..comma];
        if (header is not ("data:image/png;base64" or "data:image/jpeg;base64"))
            return null;

        var encoded = dataUrl.AsSpan(comma + 1);
        var bytes = new byte[(encoded.Length / 4 + 1) * 3];
        if (!Convert.TryFromBase64Chars(encoded, bytes, out var length) || length > 2 * 1024 * 1024)
            return null;

        var image = bytes.AsSpan(0, length);
        if (header == "data:image/png;base64" && image.Length >= 24
            && image[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            && image.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            var width = BinaryPrimitives.ReadInt32BigEndian(image[16..]);
            var height = BinaryPrimitives.ReadInt32BigEndian(image[20..]);
            return width > 0 && height > 0 ? new(image.ToArray(), "png", width, height) : null;
        }

        if (header == "data:image/jpeg;base64" && JpegSize(image) is { } size)
            return new(image.ToArray(), "jpeg", size.Width, size.Height);
        return null;
    }

    private static (int Width, int Height)? JpegSize(ReadOnlySpan<byte> image)
    {
        if (image.Length < 4 || image[0] != 255 || image[1] != 216)
            return null;

        for (var offset = 2; offset + 4 <= image.Length;)
        {
            if (image[offset++] != 255)
                return null;
            while (offset < image.Length && image[offset] == 255)
                offset++;
            if (offset + 3 > image.Length)
                return null;

            var marker = image[offset++];
            var length = BinaryPrimitives.ReadUInt16BigEndian(image[offset..]);
            if (length < 2 || offset + length > image.Length || marker is 0xDA or 0xD9)
                return null;

            if (marker is 0xC0 or 0xC1 or 0xC2 && length >= 7)
            {
                var height = BinaryPrimitives.ReadUInt16BigEndian(image[(offset + 3)..]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(image[(offset + 5)..]);
                return width > 0 && height > 0 ? (width, height) : null;
            }
            offset += length;
        }
        return null;
    }

    private static void AddSignature(ZipArchive archive, XDocument document, XElement paragraph,
        SignatureImage image, string relationshipId, string mediaStem, string altName)
    {
        const string relationshipsPath = "word/_rels/document.xml.rels";
        const string contentTypesPath = "[Content_Types].xml";
        var media = $"media/{mediaStem}.{image.Extension}";
        using (var stream = archive.CreateEntry("word/" + media).Open())
            stream.Write(image.Bytes);

        var relationships = ReadXml(archive, relationshipsPath);
        relationships.Root!.Add(new XElement(PackageRelations + "Relationship",
            new XAttribute("Id", relationshipId), new XAttribute("Target", media),
            new XAttribute("Type", OfficeRelations.NamespaceName + "/image")));
        WriteXml(archive, relationshipsPath, relationships);

        var content = ReadXml(archive, contentTypesPath);
        if (!content.Root!.Elements(ContentTypes + "Default").Any(item => (string?)item.Attribute("Extension") == image.Extension))
        {
            content.Root.AddFirst(new XElement(ContentTypes + "Default",
                new XAttribute("Extension", image.Extension), new XAttribute("ContentType", "image/" + image.Extension)));
            WriteXml(archive, contentTypesPath, content);
        }

        var scale = Math.Min(1800000d / image.Width, 600000d / image.Height);
        var width = Math.Max(1, (long)(image.Width * scale));
        var height = Math.Max(1, (long)(image.Height * scale));
        var id = document.Descendants(WordDrawing + "docPr").Select(item => (uint?)item.Attribute("id") ?? 0)
            .DefaultIfEmpty().Max() + 1;

        var picture = new XElement(Picture + "pic",
            new XElement(Picture + "nvPicPr",
                new XElement(Picture + "cNvPr", new XAttribute("id", 0), new XAttribute("name", altName)),
                new XElement(Picture + "cNvPicPr")),
            new XElement(Picture + "blipFill",
                new XElement(Drawing + "blip", new XAttribute(OfficeRelations + "embed", relationshipId)),
                new XElement(Drawing + "stretch", new XElement(Drawing + "fillRect"))),
            new XElement(Picture + "spPr",
                new XElement(Drawing + "xfrm",
                    new XElement(Drawing + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                    new XElement(Drawing + "ext", new XAttribute("cx", width), new XAttribute("cy", height))),
                new XElement(Drawing + "prstGeom", new XAttribute("prst", "rect"), new XElement(Drawing + "avLst"))));
        var inline = new XElement(WordDrawing + "inline",
            new XElement(WordDrawing + "extent", new XAttribute("cx", width), new XAttribute("cy", height)),
            new XElement(WordDrawing + "docPr", new XAttribute("id", id), new XAttribute("name", altName)),
            new XElement(Drawing + "graphic",
                new XElement(Drawing + "graphicData", new XAttribute("uri", Picture.NamespaceName), picture)));
        paragraph.Add(new XElement(Word + "r", new XElement(Word + "drawing", inline)));
    }
}
