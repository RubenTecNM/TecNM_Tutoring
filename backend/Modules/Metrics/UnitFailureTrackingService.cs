using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Metrics;

public sealed class UnitFailureTrackingService(TecNMDbContext tutoring, MainDbContext main, MetricsGroupScope groupScope)
{
    public async Task<UnitFailureResponse> ReadAsync(int period, string? teacherKey, CancellationToken cancellationToken)
    {
        var label = await FindPeriodLabelAsync(period, cancellationToken) ?? $"Periodo {period}";
        var records = await Records(period, teacherKey).AsNoTracking().OrderBy(item => item.TeacherKey)
            .ToListAsync(cancellationToken);
        var allowedGroups = await groupScope.ReadAsync(period, teacherKey, cancellationToken);
        return await ToResponseAsync(period, label, records, teacherKey, allowedGroups, cancellationToken);
    }

    public async Task<UnitFailureSaveResult> SaveAsync(SaveUnitFailureTrackingRequest request,
        string teacherKey, string email, string ip, CancellationToken cancellationToken)
    {
        var comments = request.Comments?.Trim() ?? "";
        if (request.PeriodoId < 1 || request.Version < 0 || request.Rows is null || request.Rows.Length > 200
            || comments.Length > 4000)
            return Invalid("Revisa el periodo, la cantidad de materias y la extensión del comentario.");

        var entries = new List<(string Key, string Group, decimal?[] Units)>();
        foreach (var row in request.Rows)
        {
            var key = row?.ClaveMateria?.Trim().ToUpperInvariant();
            var group = row?.Grupo?.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(key) || key.Length > 15 || string.IsNullOrWhiteSpace(group)
                || group.Length > 16 || row?.Units is not { Length: 8 } units
                || units.Any(unit => unit is { } value && (value is < 0 or > 100 || decimal.Round(value, 2) != value)))
                return Invalid("Cada fila requiere materia, grupo y ocho porcentajes válidos o en blanco.");

            entries.Add((key, group, units));
        }

        var label = await FindPeriodLabelAsync(request.PeriodoId, cancellationToken);
        if (label is null)
            return Invalid("El periodo seleccionado no existe.");
        if (!await main.Teachers.AnyAsync(teacher => teacher.Key == teacherKey && teacher.IsActive, cancellationToken))
            return Invalid("La cuenta no está vinculada a un docente activo.");

        var allowedGroups = await groupScope.ReadAsync(request.PeriodoId, teacherKey, cancellationToken);
        if (entries.Any(row => !MetricsGroupScope.Allows(allowedGroups, row.Group)))
            return Invalid("Selecciona solo grupos asignados a tu tutoría en este periodo.");

        var subjects = await AcademicSubjectCatalog.ResolveAsync(main,
            entries.Select(row => row.Key).Distinct().ToArray(), cancellationToken);
        var records = Records(request.PeriodoId, teacherKey);
        var item = await records.SingleOrDefaultAsync(cancellationToken);
        var previous = item is null ? [] : ReadRows(item);
        var previousByGroup = previous.ToDictionary(row => (row.SubjectKey, row.Group));
        var groups = new HashSet<(string SubjectKey, string Group)>();
        var proposed = new List<StoredUnitFailureRow>();
        foreach (var entry in entries)
        {
            var subjectKey = subjects.GetValueOrDefault(entry.Key)?.Key;
            if (subjectKey is null && previousByGroup.ContainsKey((entry.Key, entry.Group)))
                subjectKey = entry.Key;
            if (subjectKey is null)
                return Invalid($"La clave {entry.Key} no identifica una materia única del catálogo.");

            var group = (subjectKey, entry.Group);
            if (!groups.Add(group))
                return Invalid("Cada combinación de materia y grupo solo puede aparecer una vez.");

            var id = previousByGroup.TryGetValue(group, out var existing) ? existing.Id : Guid.NewGuid();
            proposed.Add(new StoredUnitFailureRow(id, subjectKey, entry.Group, entry.Units));
        }
        var ordered = proposed.Concat(previous.Where(row => !MetricsGroupScope.Allows(allowedGroups, row.Group)))
            .OrderBy(row => row.SubjectKey, StringComparer.Ordinal)
            .ThenBy(row => row.Group, StringComparer.Ordinal).ToArray();
        var currentVersion = item?.Version ?? 0;

        if (item is not null && SameCapture(item, ordered, comments))
            return await SavedAsync(item, label, allowedGroups, cancellationToken);
        if (request.Version != currentVersion)
            return Conflict();
        if (previous.Any(row => MetricsGroupScope.Allows(allowedGroups, row.Group) && !groups.Contains((row.SubjectKey, row.Group))))
            return Invalid("Conserva todas las materias y grupos que ya guardaste.");

        var payload = JsonSerializer.SerializeToElement(ordered, JsonSerializerOptions.Web);
        if (item is null)
        {
            item = new TutoringUnitFailureTracking
            {
                Id = Guid.NewGuid(), PeriodId = request.PeriodoId, TeacherKey = teacherKey,
                RowsPayload = payload, Comments = comments, CreatedBy = email, CreatedIp = ip, Version = 1
            };
            tutoring.UnitFailureTracking.Add(item);
        }
        else
        {
            item.RowsPayload = payload;
            item.Comments = comments;
            item.Version++;
            item.UpdatedBy = email;
            item.UpdatedIp = ip;
        }

        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException
            || exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_unit_failure_tracking_active" })
        {
            var actual = await records.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            return actual is not null && SameCapture(actual, ordered, comments)
                ? await SavedAsync(actual, label, allowedGroups, cancellationToken)
                : Conflict();
        }
        return await SavedAsync(item, label, allowedGroups, cancellationToken);
    }

    private IQueryable<TutoringUnitFailureTracking> Records(int period, string? teacherKey) =>
        tutoring.UnitFailureTracking.Where(item => !item.IsDeleted && item.PeriodId == period
            && (teacherKey == null || item.TeacherKey == teacherKey));

    private Task<string?> FindPeriodLabelAsync(int period, CancellationToken cancellationToken) =>
        main.AcademicPeriods.Where(item => item.Id == period).Select(item => item.Label).SingleOrDefaultAsync(cancellationToken);

    private async Task<UnitFailureSaveResult> SavedAsync(TutoringUnitFailureTracking item, string label,
        string[]? allowedGroups, CancellationToken cancellationToken) => new(UnitFailureSaveOutcome.Saved,
            await ToResponseAsync(item.PeriodId, label, [item], item.TeacherKey, allowedGroups, cancellationToken));

    private async Task<UnitFailureResponse> ToResponseAsync(int period, string label,
        IReadOnlyList<TutoringUnitFailureTracking> records, string? teacherKey, string[]? allowedGroups, CancellationToken cancellationToken)
    {
        if (records.Count == 0)
            return new UnitFailureResponse(period, label, 0, "", [], [], null, null);

        var snapshots = records.Select(item => new { Record = item, Rows = ReadRows(item)
            .Where(row => MetricsGroupScope.Allows(allowedGroups, row.Group)).ToArray() }).ToArray();
        var keys = snapshots.SelectMany(snapshot => snapshot.Rows.Select(row => row.SubjectKey)).Distinct().ToArray();
        var subjects = await AcademicSubjectCatalog.ResolveAsync(main, keys, cancellationToken);
        var teacherKeys = records.Select(item => item.TeacherKey).ToArray();
        var teachers = await main.Teachers.Where(item => teacherKeys.Contains(item.Key))
            .Select(item => new { item.Key, Name = item.FirstName + " " + item.LastNames })
            .ToDictionaryAsync(item => item.Key, item => item.Name, cancellationToken);

        var rows = new List<UnitFailureRow>();
        var notes = new List<UnitFailureComment>();
        foreach (var snapshot in snapshots)
        {
            var record = snapshot.Record;
            var name = teachers.GetValueOrDefault(record.TeacherKey) ?? record.TeacherKey;
            if (teacherKey is null && record.Comments.Length > 0)
                notes.Add(new UnitFailureComment(record.TeacherKey, name, record.Comments));

            rows.AddRange(snapshot.Rows.Select(row => new UnitFailureRow(row.Id, row.SubjectKey,
                subjects.GetValueOrDefault(row.SubjectKey)?.Name ?? row.SubjectKey, row.Group, record.TeacherKey,
                name, row.Units, RoundAverage(row.Units.Average()))));
        }

        var average = RoundAverage(rows.Select(row => row.Units.Average()).Average());
        var own = teacherKey is null ? null : records[0];
        return new UnitFailureResponse(period, label, own?.Version ?? 0, own?.Comments ?? "", rows, notes,
            average, records.Max(item => item.UpdatedAt ?? item.CreatedAt));
    }

    private static StoredUnitFailureRow[] ReadRows(TutoringUnitFailureTracking capture) =>
        capture.RowsPayload.Deserialize<StoredUnitFailureRow[]>(JsonSerializerOptions.Web) ?? [];

    private static bool SameCapture(TutoringUnitFailureTracking current, StoredUnitFailureRow[] proposed, string comments)
    {
        if (current.Comments != comments)
            return false;
        var rows = ReadRows(current);
        return rows.Length == proposed.Length && rows.Zip(proposed).All(pair =>
            pair.First.SubjectKey == pair.Second.SubjectKey && pair.First.Group == pair.Second.Group
            && pair.First.Units.SequenceEqual(pair.Second.Units));
    }

    private static decimal? RoundAverage(decimal? value) =>
        value is null ? null : Math.Round(value.Value, 1, MidpointRounding.AwayFromZero);

    private static UnitFailureSaveResult Invalid(string message) => new(UnitFailureSaveOutcome.Invalid, Message: message);
    private static UnitFailureSaveResult Conflict() => new(UnitFailureSaveOutcome.Conflict,
        Message: "La captura cambió desde que la abriste. Recárgala para consultar los cambios.");
}
