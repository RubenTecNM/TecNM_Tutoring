using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace TecNM.Api.Modules.TutorRoster;

public sealed record ParsedTutorRow(
    int RowNumber,
    string Email,
    string FullName,
    string CareerName,
    string? Shift,
    string Group,
    short Semester);

public sealed record ParsedStudentRow(
    int RowNumber,
    int ListNumber,
    string Matricula,
    string FirstNames,
    string PaternalLastName,
    string MaternalLastName,
    string FullName,
    string? Sex,
    bool IsRepeatingSemester,
    string? Shift,
    string? CareerName,
    short? Semester,
    string? Group);

public static class TutorRosterExcelParser
{
    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public static (IReadOnlyList<ParsedTutorRow> Rows, IReadOnlyList<RosterImportRowError> Errors) ParseTutors(Stream stream)
    {
        var table = ReadFirstWorksheet(stream);
        if (table.Count == 0)
            return ([], [new(0, "El archivo Excel no contiene filas legibles.")]);

        var headerRowIndex = FindHeaderRow(table, ["correo", "nombre"]);
        if (headerRowIndex < 0)
            return ([], [new(0, "No se encontró el encabezado esperado (Correo institucional, Nombre del tutor, Carrera, Turno, Grupo, Semestre).")]);

        var headers = BuildHeaderMap(table[headerRowIndex]);
        var emailCol = FindColumn(headers, "correo institucional", "correo");
        var nameCol = FindColumn(headers, "nombre del tutor", "nombre completo", "nombre", "tutor");
        var careerCol = FindColumn(headers, "carrera");
        var shiftCol = FindColumn(headers, "turno");
        var groupCol = FindColumn(headers, "grupo");
        var semesterCol = FindColumn(headers, "semestre");

        if (emailCol is null || nameCol is null)
            return ([], [new(headerRowIndex, "Faltan las columnas obligatorias 'Correo institucional' y 'Nombre del tutor'.")]);

        var rows = new List<ParsedTutorRow>();
        var errors = new List<RosterImportRowError>();

        foreach (var (rowNumber, cells) in table.OrderBy(item => item.Key))
        {
            if (rowNumber <= headerRowIndex) continue;

            var email = GetCell(cells, emailCol).Trim().ToLowerInvariant();
            var name = CollapseSpaces(GetCell(cells, nameCol));
            var career = CollapseSpaces(GetCell(cells, careerCol));
            var shift = NormalizeShift(GetCell(cells, shiftCol));
            var group = CollapseSpaces(GetCell(cells, groupCol)).ToUpperInvariant();
            var semesterRaw = GetCell(cells, semesterCol).Trim();

            if (string.IsNullOrEmpty(email) && string.IsNullOrEmpty(name) && string.IsNullOrEmpty(career)
                && string.IsNullOrEmpty(group) && string.IsNullOrEmpty(semesterRaw))
                continue;

            if (string.IsNullOrEmpty(email) || !email.Contains('@') || email.Length > 254)
            {
                errors.Add(new(rowNumber, "Correo institucional inválido o vacío."));
                continue;
            }
            if (string.IsNullOrEmpty(name))
            {
                errors.Add(new(rowNumber, "Falta el nombre del tutor."));
                continue;
            }
            if (string.IsNullOrEmpty(career))
                career = "Sin especificar";
            if (string.IsNullOrEmpty(group))
                group = "A";

            var semester = ParseSemester(semesterRaw);
            if (semester is null)
            {
                if (string.IsNullOrEmpty(semesterRaw))
                    semester = 1;
                else
                {
                    errors.Add(new(rowNumber, $"Semestre inválido ('{semesterRaw}'). Usa un número entre 1 y 12."));
                    continue;
                }
            }

            rows.Add(new ParsedTutorRow(rowNumber, email, name, career, shift, group, semester.Value));
        }

        return (rows, errors);
    }

    public static (IReadOnlyList<ParsedStudentRow> Rows, IReadOnlyList<RosterImportRowError> Errors) ParseStudents(Stream stream)
    {
        var table = ReadFirstWorksheet(stream);
        if (table.Count == 0)
            return ([], [new(0, "El archivo Excel no contiene filas legibles.")]);

        var headerRowIndex = FindHeaderRow(table, ["matricula", "nombre"]);
        if (headerRowIndex < 0)
            return ([], [new(0, "No se encontró el encabezado esperado (Matrícula, Nombre(s), Apellido paterno, Apellido materno o Nombre del Alumno).")]);

        var headers = BuildHeaderMap(table[headerRowIndex]);
        var numCol = FindColumn(headers, "no.", "no", "nu", "numero de lista", "numero");
        var matCol = FindColumn(headers, "matricula", "numero de control", "no. control", "control");
        var firstNamesCol = FindColumn(headers, "nombre(s)", "nombres");
        var paternalCol = FindColumn(headers, "apellido paterno", "primer apellido", "paterno");
        var maternalCol = FindColumn(headers, "apellido materno", "segundo apellido", "materno");
        var nameCol = FindColumn(headers, "nombre del alumno", "nombre completo", "alumno", "nombre");
        var sexCol = FindColumn(headers, "sexo(h/m)", "sexo (h/m)", "sexo", "genero");
        var repeatingCol = FindColumn(headers, "recursando semestre", "recursando", "recursador", "recursa");
        var shiftCol = FindColumn(headers, "turno");
        var careerCol = FindColumn(headers, "carrera");
        var semesterCol = FindColumn(headers, "semestre");
        var groupCol = FindColumn(headers, "grupo");

        var hasStructuredName = paternalCol is not null && (firstNamesCol is not null || nameCol is not null);
        if (matCol is null || (!hasStructuredName && nameCol is null))
            return ([], [new(headerRowIndex, "Faltan las columnas obligatorias 'Matrícula' y nombre del alumno.")]);

        var rows = new List<ParsedStudentRow>();
        var errors = new List<RosterImportRowError>();
        var autoNumber = 0;

        foreach (var (rowNumber, cells) in table.OrderBy(item => item.Key))
        {
            if (rowNumber <= headerRowIndex) continue;

            var numRaw = GetCell(cells, numCol).Trim();
            var matricula = string.Concat(GetCell(cells, matCol).Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
            var shift = NormalizeShift(GetCell(cells, shiftCol));
            var career = CollapseSpaces(GetCell(cells, careerCol));
            var semesterRaw = GetCell(cells, semesterCol).Trim();
            var group = CollapseSpaces(GetCell(cells, groupCol)).ToUpperInvariant();
            var sexRaw = GetCell(cells, sexCol).Trim();
            var repeatingRaw = GetCell(cells, repeatingCol).Trim();

            string firstNames;
            string paternal;
            string maternal;
            string fullName;

            if (hasStructuredName)
            {
                firstNames = CollapseSpaces(GetCell(cells, firstNamesCol ?? nameCol));
                paternal = CollapseSpaces(GetCell(cells, paternalCol));
                maternal = CollapseSpaces(GetCell(cells, maternalCol));
                fullName = FormatCanonicalName(paternal, maternal, firstNames);
            }
            else
            {
                var rawFull = CollapseSpaces(GetCell(cells, nameCol));
                (paternal, maternal, firstNames) = SplitLegacyFullName(rawFull);
                fullName = FormatCanonicalName(paternal, maternal, firstNames);
            }

            if (string.IsNullOrEmpty(matricula) && string.IsNullOrEmpty(fullName) && string.IsNullOrEmpty(numRaw))
                continue;

            if (string.IsNullOrEmpty(matricula) || matricula.Length > 32)
            {
                errors.Add(new(rowNumber, "Matrícula vacía o excede 32 caracteres."));
                continue;
            }
            if (string.IsNullOrEmpty(fullName))
            {
                errors.Add(new(rowNumber, $"Falta el nombre del alumno para la matrícula {matricula}."));
                continue;
            }

            autoNumber++;
            var listNumber = int.TryParse(numRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedNum) && parsedNum > 0
                ? parsedNum
                : autoNumber;

            var sex = NormalizeSex(sexRaw);
            if (!string.IsNullOrEmpty(sexRaw) && sex is null)
            {
                errors.Add(new(rowNumber, $"Valor de sexo inválido ('{sexRaw}'). Usa H o M."));
                continue;
            }

            var isRepeating = ParseBooleanFlag(repeatingRaw);

            short? semester = null;
            if (!string.IsNullOrEmpty(semesterRaw))
                semester = ParseSemester(semesterRaw);

            rows.Add(new ParsedStudentRow(
                rowNumber,
                listNumber,
                matricula,
                firstNames.Length > 120 ? firstNames[..120] : firstNames,
                paternal.Length > 80 ? paternal[..80] : paternal,
                maternal.Length > 80 ? maternal[..80] : maternal,
                fullName.Length > 160 ? fullName[..160] : fullName,
                sex,
                isRepeating,
                shift,
                string.IsNullOrEmpty(career) ? null : career,
                semester,
                string.IsNullOrEmpty(group) ? null : group));
        }

        return (rows, errors);
    }

    public static string FormatCanonicalName(string paternal, string maternal, string firstNames)
    {
        var parts = new[] { CollapseSpaces(paternal), CollapseSpaces(maternal), CollapseSpaces(firstNames) }
            .Where(p => !string.IsNullOrEmpty(p));
        return string.Join(' ', parts);
    }

    private static (string Paternal, string Maternal, string FirstNames) SplitLegacyFullName(string fullName)
    {
        var parts = CollapseSpaces(fullName).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return ("", "", "");
        if (parts.Length == 1) return ("", "", parts[0]);
        if (parts.Length == 2) return (parts[1], "", parts[0]);
        return (parts[0], parts[1], string.Join(' ', parts[2..]));
    }

    private static bool ParseBooleanFlag(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var norm = NormalizeToken(raw);
        return norm is "si" or "s" or "1" or "true" or "x" or "recursando";
    }

    private static Dictionary<int, Dictionary<int, string>> ReadFirstWorksheet(Stream stream)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var sharedStrings = ReadSharedStrings(archive);
        var sheetEntry = archive.GetEntry("xl/worksheets/sheet1.xml")
            ?? archive.Entries.FirstOrDefault(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase)
                && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));

        if (sheetEntry is null)
            return [];

        using var sheetStream = sheetEntry.Open();
        var doc = XDocument.Load(sheetStream);
        var result = new Dictionary<int, Dictionary<int, string>>();

        foreach (var row in doc.Descendants(Ns + "row"))
        {
            if (!int.TryParse(row.Attribute("r")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rowNum))
                continue;

            var rowCells = new Dictionary<int, string>();
            foreach (var cell in row.Elements(Ns + "c"))
            {
                var cellRef = cell.Attribute("r")?.Value;
                if (string.IsNullOrEmpty(cellRef)) continue;
                var colIndex = ColumnIndexFromRef(cellRef);
                var value = ReadCellValue(cell, sharedStrings);
                if (!string.IsNullOrWhiteSpace(value))
                    rowCells[colIndex] = value;
            }

            if (rowCells.Count > 0)
                result[rowNum] = rowCells;
        }

        return result;
    }

    private static List<string> ReadSharedStrings(ZipArchive archive)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml");
        if (entry is null) return [];

        using var s = entry.Open();
        var doc = XDocument.Load(s);
        return doc.Descendants(Ns + "si")
            .Select(si => string.Concat(si.Descendants(Ns + "t").Select(t => t.Value)))
            .ToList();
    }

    private static string ReadCellValue(XElement cell, List<string> sharedStrings)
    {
        var type = cell.Attribute("t")?.Value;
        if (type == "s")
        {
            var idxText = cell.Element(Ns + "v")?.Value;
            return int.TryParse(idxText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx)
                && idx >= 0 && idx < sharedStrings.Count
                ? sharedStrings[idx]
                : "";
        }
        if (type == "inlineStr")
            return string.Concat(cell.Descendants(Ns + "t").Select(t => t.Value));

        return cell.Element(Ns + "v")?.Value ?? "";
    }

    private static int ColumnIndexFromRef(string cellRef)
    {
        var col = 0;
        foreach (var ch in cellRef)
        {
            if (!char.IsLetter(ch)) break;
            col = col * 26 + (char.ToUpperInvariant(ch) - 'A' + 1);
        }
        return col;
    }

    private static int FindHeaderRow(Dictionary<int, Dictionary<int, string>> table, string[] requiredTokens)
    {
        foreach (var (rowNum, cells) in table.OrderBy(item => item.Key).Take(15))
        {
            var normalized = cells.Values.Select(NormalizeToken).ToArray();
            if (requiredTokens.All(token => normalized.Any(h => h.Contains(token, StringComparison.Ordinal))))
                return rowNum;
        }
        return -1;
    }

    private static Dictionary<int, string> BuildHeaderMap(Dictionary<int, string> row) =>
        row.ToDictionary(pair => pair.Key, pair => NormalizeToken(pair.Value));

    private static int? FindColumn(Dictionary<int, string> headers, params string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            var token = NormalizeToken(candidate);
            var exact = headers.FirstOrDefault(pair => pair.Value == token);
            if (exact.Key > 0) return exact.Key;
        }
        foreach (var candidate in candidates)
        {
            var token = NormalizeToken(candidate);
            var partial = headers.FirstOrDefault(pair => pair.Value.Contains(token, StringComparison.Ordinal));
            if (partial.Key > 0) return partial.Key;
        }
        return null;
    }

    private static string GetCell(Dictionary<int, string> cells, int? col) =>
        col is not null && cells.TryGetValue(col.Value, out var val) ? val : "";

    private static string NormalizeToken(string raw)
    {
        var decomposed = CollapseSpaces(raw).ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string CollapseSpaces(string raw) =>
        string.Join(' ', raw.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static short? ParseSemester(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (short.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var val) && val is >= 1 and <= 12)
            return val;
        return null;
    }

    public static string? NormalizeShift(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var norm = NormalizeToken(raw);
        if (norm.StartsWith("mat", StringComparison.Ordinal)) return "Matutino";
        if (norm.StartsWith("ves", StringComparison.Ordinal)) return "Vespertino";
        var cleaned = CollapseSpaces(raw);
        return cleaned.Length > 20 ? cleaned[..20] : cleaned;
    }

    public static string? NormalizeSex(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var norm = NormalizeToken(raw);
        if (norm is "h" or "hombre" or "masculino" or "m_h") return "H";
        if (norm is "m" or "f" or "mujer" or "femenino") return "M";
        return null;
    }
}
