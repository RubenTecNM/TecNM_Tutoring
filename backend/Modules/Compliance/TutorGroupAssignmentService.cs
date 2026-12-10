using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Compliance;

public sealed record CareerOptionResponse(int Id, string Name, string? ShortName);

public sealed record TutorGroupAssignmentResponse(
    Guid Id, int PeriodoId, string DocenteClave, string? DocenteName, int? CarreraId,
    string CareerName, short Semestre, string Grupo, string? Turno, DateTimeOffset UpdatedAt);

public sealed record TutorGroupAssignmentListResponse(
    IReadOnlyList<TutorGroupAssignmentResponse> Data, IReadOnlyList<CareerOptionResponse> Careers);

public sealed record UpsertTutorGroupAssignmentRequest(
    int PeriodoId, string? DocenteClave, int? CarreraId, string? CareerName,
    short Semestre, string? Grupo, string? Turno);

public enum TutorGroupSaveOutcome { Created, Updated, Existing, Invalid, Conflict }
public enum TutorGroupDeleteOutcome { Deleted, NotFound }

public sealed record TutorGroupSaveResult(
    TutorGroupSaveOutcome Outcome, TutorGroupAssignmentResponse? Assignment = null, string? Message = null);

public sealed class TutorGroupAssignmentService(MainDbContext main, TecNMDbContext tutoring)
{
    internal const string GroupConflictMessage = "El tutor ya tiene otro grupo asignado en este periodo. Revisa la asignación en el padrón.";

    private static readonly HashSet<string> ValidShifts = ["Matutino", "Vespertino", "Nocturno", "Mixto"];

    public async Task<TutorGroupAssignmentListResponse?> ListAsync(int periodId, string? teacherKey, bool includeCatalog,
        CancellationToken cancellationToken)
    {
        if (periodId < 1)
            return null;

        var query = tutoring.GroupAssignments.AsNoTracking()
            .Where(item => !item.IsDeleted && item.PeriodId == periodId);
        if (teacherKey is not null)
            query = query.Where(item => item.TeacherKey == teacherKey);

        var items = await query.OrderBy(item => item.TeacherKey).ThenBy(item => item.Semester).ThenBy(item => item.Group)
            .ToListAsync(cancellationToken);
        var keys = items.Select(item => item.TeacherKey).Distinct().ToArray();
        var teachers = keys.Length == 0
            ? []
            : await main.Teachers.Where(teacher => keys.Contains(teacher.Key))
                .Select(teacher => new { teacher.Key, Name = teacher.FirstName + " " + teacher.LastNames })
                .ToDictionaryAsync(teacher => teacher.Key, teacher => teacher.Name, cancellationToken);

        var careers = includeCatalog
            ? await main.Careers.Where(career => career.IsActive)
                .OrderBy(career => career.Name)
                .Select(career => new CareerOptionResponse(career.Id, career.Name, career.ShortName))
                .ToListAsync(cancellationToken)
            : [];

        var data = items.Select(item => ToResponse(item, teachers.GetValueOrDefault(item.TeacherKey))).ToArray();
        return new TutorGroupAssignmentListResponse(data, careers);
    }

    public async Task<TutorGroupSaveResult> UpsertAsync(UpsertTutorGroupAssignmentRequest request, string email,
        string ip, CancellationToken cancellationToken)
    {
        var teacherKey = request.DocenteClave?.Trim().ToUpperInvariant();
        var group = CleanGroup(request.Grupo);
        var shift = CleanShift(request.Turno);
        if (request.PeriodoId < 1 || string.IsNullOrWhiteSpace(teacherKey) || teacherKey.Length > 64
            || request.Semestre is < 1 or > 12 || group is null
            || (request.Turno is not null && !string.IsNullOrWhiteSpace(request.Turno) && shift is null))
        {
            return new(TutorGroupSaveOutcome.Invalid,
                Message: "Revisa el periodo, la clave docente, el semestre (1–12), el grupo y el turno.");
        }

        if (!await main.AcademicPeriods.AnyAsync(period => period.Id == request.PeriodoId, cancellationToken))
            return new(TutorGroupSaveOutcome.Invalid, Message: "El periodo seleccionado no existe.");

        var teacher = await main.Teachers
            .Where(item => item.Key == teacherKey && item.IsActive)
            .Select(item => new { item.Key, Name = item.FirstName + " " + item.LastNames })
            .SingleOrDefaultAsync(cancellationToken);
        if (teacher is null)
            return new(TutorGroupSaveOutcome.Invalid, Message: "Selecciona un docente activo del catálogo institucional.");

        var (careerId, careerName) = await ResolveCareerAsync(request.CarreraId, request.CareerName, cancellationToken);
        if (careerName is null)
            return new(TutorGroupSaveOutcome.Invalid, Message: "Selecciona o escribe una carrera válida (máximo 90 caracteres).");

        var activeAssignments = await tutoring.GroupAssignments
            .Where(item => !item.IsDeleted && item.PeriodId == request.PeriodoId && item.TeacherKey == teacherKey)
            .Take(2).ToListAsync(cancellationToken);
        var existing = activeAssignments.FirstOrDefault();
        if (activeAssignments.Count > 1 || (existing is not null && existing.Group != group))
            return new(TutorGroupSaveOutcome.Conflict, Message: GroupConflictMessage);

        if (existing is not null)
        {
            if (existing.CareerId == careerId && existing.CareerName == careerName
                && existing.Semester == request.Semestre && existing.Shift == shift)
            {
                return new(TutorGroupSaveOutcome.Existing, ToResponse(existing, teacher.Name));
            }

            existing.CareerId = careerId;
            existing.CareerName = careerName;
            existing.Semester = request.Semestre;
            existing.Shift = shift;
            existing.UpdatedBy = email;
            existing.UpdatedIp = ip;
            try
            {
                await tutoring.SaveChangesAsync(cancellationToken);
                return new(TutorGroupSaveOutcome.Updated, ToResponse(existing, teacher.Name));
            }
            catch (DbUpdateConcurrencyException)
            {
                return new(TutorGroupSaveOutcome.Conflict,
                    Message: "La asignación fue modificada por otra sesión. Actualiza la vista.");
            }
        }

        var created = new TutoringGroupAssignment
        {
            Id = Guid.NewGuid(),
            PeriodId = request.PeriodoId,
            TeacherKey = teacherKey,
            CareerId = careerId,
            CareerName = careerName,
            Semester = request.Semestre,
            Group = group,
            Shift = shift,
            CreatedBy = email,
            CreatedIp = ip
        };
        tutoring.GroupAssignments.Add(created);
        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
            return new(TutorGroupSaveOutcome.Created, ToResponse(created, teacher.Name));
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "uq_tutor_group_assignments_active" })
        {
            tutoring.Entry(created).State = EntityState.Detached;
            var current = await tutoring.GroupAssignments.AsNoTracking().FirstOrDefaultAsync(item =>
                !item.IsDeleted && item.PeriodId == request.PeriodoId && item.TeacherKey == teacherKey && item.Group == group,
                cancellationToken);
            return current is not null && current.CareerId == careerId && current.CareerName == careerName
                && current.Semester == request.Semestre && current.Shift == shift
                ? new(TutorGroupSaveOutcome.Existing, ToResponse(current, teacher.Name))
                : new(TutorGroupSaveOutcome.Conflict, Message: current is null ? GroupConflictMessage : "La asignación cambió en otra sesión. Actualiza la vista.");
        }
    }

    public async Task<TutorGroupDeleteOutcome> DeleteAsync(Guid id, string email, string ip,
        CancellationToken cancellationToken)
    {
        var item = await tutoring.GroupAssignments.SingleOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (item is null)
            return TutorGroupDeleteOutcome.NotFound;
        if (item.IsDeleted)
            return TutorGroupDeleteOutcome.Deleted;

        var now = DateTimeOffset.UtcNow;
        item.IsDeleted = true;
        item.DeletedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
        item.DeletedBy = item.UpdatedBy = email;
        item.DeletedIp = item.UpdatedIp = ip;
        try
        {
            await tutoring.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            var current = await tutoring.GroupAssignments.AsNoTracking()
                .SingleOrDefaultAsync(entry => entry.Id == id, cancellationToken);
            if (current is null)
                return TutorGroupDeleteOutcome.NotFound;
        }

        return TutorGroupDeleteOutcome.Deleted;
    }

    public async Task<IReadOnlyList<GroupStudentItem>> ApplyPrefillAsync(int periodId, string teacherKey,
        Dictionary<string, string> prefilledData, CancellationToken cancellationToken)
    {
        var groups = await tutoring.GroupAssignments.AsNoTracking()
            .Where(item => !item.IsDeleted && item.PeriodId == periodId && item.TeacherKey == teacherKey)
            .Take(2).ToListAsync(cancellationToken);
        if (groups.Count != 1)
            return [];

        var assignment = groups[0];
        prefilledData["carrera"] = assignment.CareerName;
        prefilledData["semestre"] = $"{assignment.Semester}°";
        prefilledData["grupo"] = assignment.Group;
        if (!string.IsNullOrWhiteSpace(assignment.Shift))
            prefilledData["turno"] = assignment.Shift;
        prefilledData["grupos_asignados"] = $"{assignment.Group} ({assignment.CareerName})";

        var uploadedStudents = await tutoring.GroupStudents.AsNoTracking()
            .Where(s => !s.IsDeleted && s.AssignmentId == assignment.Id)
            .OrderBy(s => s.ListNumber)
            .ThenBy(s => s.FullName)
            .Select(s => new { s.ListNumber, s.Matricula, s.FullName, s.Sex })
            .ToListAsync(cancellationToken);

        IReadOnlyList<GroupStudentItem> roster;
        if (uploadedStudents.Count > 0)
        {
            roster = uploadedStudents
                .Select(s => new GroupStudentItem(s.ListNumber, s.Matricula, s.FullName))
                .ToArray();
            var men = uploadedStudents.Count(s => string.Equals(s.Sex, "H", StringComparison.OrdinalIgnoreCase));
            var women = uploadedStudents.Count(s => string.Equals(s.Sex, "M", StringComparison.OrdinalIgnoreCase));
            if (men > 0 || women > 0)
            {
                prefilledData["hombres"] = men.ToString(CultureInfo.InvariantCulture);
                prefilledData["mujeres"] = women.ToString(CultureInfo.InvariantCulture);
            }
        }
        else
        {
            roster = await ResolveGroupStudentsAsync(assignment, cancellationToken);
        }

        if (roster.Count > 0)
            prefilledData["total_alumnos"] = roster.Count.ToString(CultureInfo.InvariantCulture);
        return roster;
    }

    private async Task<IReadOnlyList<GroupStudentItem>> ResolveGroupStudentsAsync(TutoringGroupAssignment group,
        CancellationToken cancellationToken)
    {
        var careerId = group.CareerId;
        if (careerId is null)
        {
            var careers = await main.Careers.ToListAsync(cancellationToken);
            careerId = MatchCareer(careers, group.CareerName)?.Id;
        }
        if (careerId is null)
            return [];

        var candidates = await main.Students
            .Where(student => (student.IsEnrolled || student.StatusId == "ACT")
                && student.CareerId == careerId.Value
                && student.Semester == group.Semester)
            .OrderBy(student => student.LastNames)
            .ThenBy(student => student.FirstName)
            .ThenBy(student => student.EnrollmentNumber)
            .Select(student => new
            {
                student.EnrollmentNumber,
                student.FirstName,
                student.LastNames,
                student.Section
            })
            .ToListAsync(cancellationToken);
        var section = ExtractSection(group.Group);
        if (section.Length == 0)
            return [];

        return candidates
            .Where(student => string.Equals(student.Section?.Trim(), section, StringComparison.OrdinalIgnoreCase))
            .Select((student, index) => new GroupStudentItem(
                index + 1,
                student.EnrollmentNumber,
                $"{student.FirstName} {student.LastNames}".Trim()))
            .ToArray();
    }

    private static string ExtractSection(string groupName)
    {
        var letters = new string(groupName.Trim().Reverse().TakeWhile(char.IsLetter).Reverse().ToArray());
        return letters.ToUpperInvariant();
    }

    public async Task<bool> SyncFromMatrixPayloadAsync(int periodId, JsonElement payload, string email, string ip,
        CancellationToken cancellationToken)
    {
        if (payload.ValueKind != JsonValueKind.Object
            || !payload.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
            return true;

        var teachers = await main.Teachers.Where(teacher => teacher.IsActive)
            .Select(teacher => new { teacher.Key, FullName = teacher.FirstName + " " + teacher.LastNames })
            .ToListAsync(cancellationToken);
        if (teachers.Count == 0)
            return true;

        var byKey = teachers.ToDictionary(item => item.Key.ToUpperInvariant(), item => item.Key);
        var byName = teachers.GroupBy(item => Normalize(item.FullName))
            .Where(group => group.Key.Length > 0 && group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Key);

        var careers = await main.Careers.ToListAsync(cancellationToken);
        var existing = await tutoring.GroupAssignments
            .Where(item => !item.IsDeleted && item.PeriodId == periodId)
            .ToListAsync(cancellationToken);
        var existingMap = existing.ToLookup(item => item.TeacherKey);
        var touched = new Dictionary<string, (string Group, string Career, short Semester, string Shift)>();
        var changed = false;

        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object)
                continue;

            var rawClave = ReadString(row, "tutorClave").ToUpperInvariant();
            var rawName = ReadString(row, "tutorName");
            var resolvedTeacher = rawClave.Length > 0 && byKey.TryGetValue(rawClave, out var keyMatch)
                ? keyMatch
                : byKey.TryGetValue(rawName.ToUpperInvariant(), out var codeInName)
                    ? codeInName
                    : byName.GetValueOrDefault(Normalize(rawName));
            if (resolvedTeacher is null)
                continue;

            var rawSemester = new string(ReadString(row, "semester").Where(char.IsDigit).ToArray());
            if (!short.TryParse(rawSemester, NumberStyles.Integer, CultureInfo.InvariantCulture, out var semester)
                || semester is < 1 or > 12)
                continue;

            var rawCareer = ReadString(row, "career");
            if (rawCareer.Length == 0)
                continue;

            var matchedCareer = MatchCareer(careers, rawCareer);
            var careerId = matchedCareer?.Id;
            var careerName = matchedCareer?.Name ?? (rawCareer.Length > 90 ? rawCareer[..90] : rawCareer);
            var shift = CleanShift(ReadString(row, "shift")) ?? "Matutino";
            var group = CleanGroup(ReadString(row, "groupName"));
            if (group is null)
                continue;

            var selection = (group, careerName, semester, shift);
            if (touched.TryGetValue(resolvedTeacher, out var previous))
            {
                if (previous != selection)
                    return false;
                continue;
            }

            touched.Add(resolvedTeacher, selection);
            var assignments = existingMap[resolvedTeacher];
            var current = assignments.FirstOrDefault();
            if (assignments.Skip(1).Any() || (current is not null && current.Group != group))
                return false;

            if (current is not null)
            {
                if (current.CareerId == careerId && current.CareerName == careerName
                    && current.Semester == semester && current.Shift == shift)
                    continue;

                current.CareerId = careerId;
                current.CareerName = careerName;
                current.Semester = semester;
                current.Shift = shift;
                current.UpdatedBy = email;
                current.UpdatedIp = ip;
                changed = true;
            }
            else
            {
                tutoring.GroupAssignments.Add(new TutoringGroupAssignment
                {
                    Id = Guid.NewGuid(),
                    PeriodId = periodId,
                    TeacherKey = resolvedTeacher,
                    CareerId = careerId,
                    CareerName = careerName,
                    Semester = semester,
                    Group = group,
                    Shift = shift,
                    CreatedBy = email,
                    CreatedIp = ip
                });
                changed = true;
            }
        }

        if (changed)
            await tutoring.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task<(int? CareerId, string? CareerName)> ResolveCareerAsync(int? careerId, string? rawCareerName,
        CancellationToken cancellationToken)
    {
        if (careerId is > 0)
        {
            var career = await main.Careers.SingleOrDefaultAsync(item => item.Id == careerId.Value, cancellationToken);
            return career is null ? (null, null) : (career.Id, career.Name);
        }

        var trimmed = rawCareerName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed.Length > 90)
            return (null, null);

        var careers = await main.Careers.ToListAsync(cancellationToken);
        var matched = MatchCareer(careers, trimmed);
        return matched is not null ? (matched.Id, matched.Name) : (null, trimmed);
    }

    private static AcademicCareer? MatchCareer(IReadOnlyList<AcademicCareer> careers, string input)
    {
        var norm = Normalize(input);
        return careers.FirstOrDefault(item =>
            Normalize(item.Name) == norm || (item.ShortName is not null && Normalize(item.ShortName) == norm));
    }

    private static string? CleanGroup(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var clean = raw.Trim().ToUpperInvariant();
        return clean.Length <= 16 && clean.Any(char.IsLetterOrDigit) ? clean : null;
    }

    private static string? CleanShift(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var clean = raw.Trim();
        return ValidShifts.FirstOrDefault(item => item.Equals(clean, StringComparison.OrdinalIgnoreCase));
    }

    private static string ReadString(JsonElement row, string key) =>
        row.TryGetProperty(key, out var prop) && prop.ValueKind is JsonValueKind.String or JsonValueKind.Number
            ? prop.ToString().Trim()
            : "";

    private static string Normalize(string value) => string.Concat(value.Trim().Normalize(NormalizationForm.FormD)
        .Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)).ToLowerInvariant();

    private static TutorGroupAssignmentResponse ToResponse(TutoringGroupAssignment item, string? teacherName) =>
        new(item.Id, item.PeriodId, item.TeacherKey, teacherName, item.CareerId, item.CareerName,
            item.Semester, item.Group, item.Shift, item.UpdatedAt ?? item.CreatedAt);
}
