using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;
using TecNM.Api.Modules.AcademicPeriods;
using TecNM.Api.Modules.Auth;

namespace TecNM.Api.Modules.TutorRoster;

public sealed class TutorRosterService(
    TecNMDbContext tutoring,
    TimeProvider clock,
    IConfiguration configuration)
{
    public async Task<RosterOperationResult<CoordinatorTutorRosterResponse>> GetCoordinatorRosterAsync(
        int periodId, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        var assignments = await tutoring.GroupAssignments.AsNoTracking()
            .Where(item => !item.IsDeleted && item.PeriodId == periodId)
            .OrderBy(item => item.CareerName)
            .ThenBy(item => item.Semester)
            .ThenBy(item => item.Group)
            .ToListAsync(cancellationToken);

        var assignmentIds = assignments.Select(a => a.Id).ToArray();
        var teacherKeys = assignments.Select(a => a.TeacherKey).Distinct().ToArray();

        var studentCounts = assignmentIds.Length == 0
            ? new Dictionary<Guid, int>()
            : await tutoring.GroupStudents.AsNoTracking()
                .Where(s => !s.IsDeleted && assignmentIds.Contains(s.AssignmentId))
                .GroupBy(s => s.AssignmentId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        var users = teacherKeys.Length == 0
            ? new Dictionary<string, User>(StringComparer.OrdinalIgnoreCase)
            : (await tutoring.Users.AsNoTracking()
                .Where(u => u.DocenteClave != null && teacherKeys.Contains(u.DocenteClave))
                .ToListAsync(cancellationToken))
                .GroupBy(u => u.DocenteClave!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var careers = await LoadCareersAsync(cancellationToken);

        var items = assignments.Select(a =>
        {
            users.TryGetValue(a.TeacherKey, out var user);
            var fullName = user?.Name ?? a.TeacherKey;
            var email = user?.Email ?? "";
            var role = user?.Role ?? "Pending";

            return new TutorRosterItemResponse(
                a.Id,
                a.PeriodId,
                a.TeacherKey,
                email,
                fullName,
                role,
                a.CareerId,
                a.CareerName,
                a.Semester,
                a.Group,
                a.Shift,
                studentCounts.GetValueOrDefault(a.Id),
                a.UpdatedAt ?? a.CreatedAt);
        }).ToArray();

        return new(RosterOperationStatus.Ok, new CoordinatorTutorRosterResponse(
            period.Id, period.Label, window, items, careers));
    }

    public async Task<RosterOperationResult<RosterImportResponse>> ImportTutorsExcelAsync(
        int periodId, Stream fileStream, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var (rows, parseErrors) = TutorRosterExcelParser.ParseTutors(fileStream);
        var errors = parseErrors.ToList();
        if (rows.Count == 0 && errors.Count == 0)
            return new(RosterOperationStatus.BadRequest, Message: "El archivo Excel no contiene tutores para importar.");

        var created = 0;
        var updated = 0;
        var skipped = errors.Count;
        var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var careers = await tutoring.Careers.AsNoTracking().Where(c => !c.IsDeleted).ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            if (!seenEmails.Add(row.Email))
            {
                errors.Add(new(row.RowNumber, $"Correo duplicado en el archivo: {row.Email}."));
                skipped++;
                continue;
            }

            var outcome = await UpsertSingleTutorAsync(
                periodId, null, row.Email, row.FullName, row.CareerName, row.Semester, row.Group, row.Shift,
                careers, actorEmail, actorIp, cancellationToken);

            if (outcome.Error is not null)
            {
                errors.Add(new(row.RowNumber, outcome.Error));
                skipped++;
            }
            else if (outcome.Created)
                created++;
            else
                updated++;
        }

        return new(RosterOperationStatus.Ok, new RosterImportResponse(created, updated, skipped, errors));
    }

    public async Task<RosterOperationResult<TutorRosterItemResponse>> UpsertCoordinatorTutorAsync(
        UpsertCoordinatorTutorRequest request, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(request.PeriodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var email = request.Email.Trim().ToLowerInvariant();
        var fullName = request.FullName.Trim();
        var careerName = request.CareerName.Trim();
        var group = request.Group.Trim().ToUpperInvariant();
        var shift = TutorRosterExcelParser.NormalizeShift(request.Shift);

        if (string.IsNullOrEmpty(email) || !email.Contains('@') || email.Length > 254)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa un correo institucional válido.");
        if (string.IsNullOrEmpty(fullName) || fullName.Length > 160)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa el nombre completo del tutor.");
        if (string.IsNullOrEmpty(careerName) || careerName.Length > 90)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa una carrera válida.");
        if (request.Semester is < 1 or > 12)
            return new(RosterOperationStatus.BadRequest, Message: "El semestre debe estar entre 1 y 12.");
        if (string.IsNullOrEmpty(group) || group.Length > 16)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa un grupo válido.");

        var careers = await tutoring.Careers.AsNoTracking().Where(c => !c.IsDeleted).ToListAsync(cancellationToken);
        var outcome = await UpsertSingleTutorAsync(
            request.PeriodId, request.AssignmentId, email, fullName, careerName, request.Semester, group, shift,
            careers, actorEmail, actorIp, cancellationToken);

        if (outcome.Error is not null || outcome.Assignment is null || outcome.User is null)
            return new(RosterOperationStatus.BadRequest, Message: outcome.Error ?? "No se pudo guardar el tutor.");

        var studentCount = await tutoring.GroupStudents.AsNoTracking()
            .CountAsync(s => !s.IsDeleted && s.AssignmentId == outcome.Assignment.Id, cancellationToken);

        return new(RosterOperationStatus.Ok, new TutorRosterItemResponse(
            outcome.Assignment.Id,
            outcome.Assignment.PeriodId,
            outcome.Assignment.TeacherKey,
            outcome.User.Email,
            outcome.User.Name,
            outcome.User.Role,
            outcome.Assignment.CareerId,
            outcome.Assignment.CareerName,
            outcome.Assignment.Semester,
            outcome.Assignment.Group,
            outcome.Assignment.Shift,
            studentCount,
            outcome.Assignment.UpdatedAt ?? outcome.Assignment.CreatedAt));
    }

    public async Task<RosterOperationResult<object>> RemoveCoordinatorTutorAsync(
        Guid assignmentId, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var assignment = await tutoring.GroupAssignments
            .FirstOrDefaultAsync(a => a.Id == assignmentId && !a.IsDeleted, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.NotFound, Message: "La asignación del tutor no existe.");

        var period = await FindPeriodAsync(assignment.PeriodId, cancellationToken);
        if (period is not null)
        {
            var window = EvaluateEditWindow(period.Id, period.Label);
            if (!window.IsEditable)
                return new(RosterOperationStatus.Forbidden, Message: window.Message);
        }

        var now = clock.GetUtcNow();
        assignment.IsDeleted = true;
        assignment.DeletedAt = now;
        assignment.DeletedBy = actorEmail;
        assignment.DeletedIp = actorIp;

        // Soft delete alumnos asociados a esa asignación
        var students = await tutoring.GroupStudents
            .Where(s => s.AssignmentId == assignment.Id && !s.IsDeleted)
            .ToListAsync(cancellationToken);
        foreach (var student in students)
        {
            student.IsDeleted = true;
            student.DeletedAt = now;
            student.DeletedBy = actorEmail;
            student.DeletedIp = actorIp;
        }

        // Si el usuario tiene rol User y ya no tiene otra asignación activa en este periodo, regresar a Pending
        var hasOtherInPeriod = await tutoring.GroupAssignments.AsNoTracking()
            .AnyAsync(a => !a.IsDeleted && a.PeriodId == assignment.PeriodId
                && a.TeacherKey == assignment.TeacherKey && a.Id != assignment.Id, cancellationToken);

        if (!hasOtherInPeriod)
        {
            var user = await tutoring.Users
                .FirstOrDefaultAsync(u => u.DocenteClave == assignment.TeacherKey, cancellationToken);
            if (user is not null && string.Equals(user.Role, "User", StringComparison.Ordinal))
                user.Role = AuthService.DefaultRole; // "Pending"
        }

        await tutoring.SaveChangesAsync(cancellationToken);
        return new(RosterOperationStatus.Ok);
    }

    public async Task<RosterOperationResult<TutorOwnRosterResponse>> GetTutorOwnRosterAsync(
        int periodId, string teacherKey, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        var careers = await LoadCareersAsync(cancellationToken);

        var assignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == periodId && a.TeacherKey == teacherKey, cancellationToken);

        if (assignment is null)
        {
            return new(RosterOperationStatus.Ok, new TutorOwnRosterResponse(
                period.Id, period.Label, window, null, [], careers));
        }

        var students = await tutoring.GroupStudents.AsNoTracking()
            .Where(s => !s.IsDeleted && s.AssignmentId == assignment.Id)
            .OrderBy(s => s.ListNumber)
            .ThenBy(s => s.FullName)
            .Select(s => new GroupStudentRowResponse(s.Id, s.ListNumber, s.Matricula, s.FullName, s.Sex))
            .ToArrayAsync(cancellationToken);

        var user = await tutoring.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.DocenteClave == teacherKey, cancellationToken);

        var assignmentDto = new TutorRosterItemResponse(
            assignment.Id,
            assignment.PeriodId,
            assignment.TeacherKey,
            user?.Email ?? "",
            user?.Name ?? teacherKey,
            user?.Role ?? "User",
            assignment.CareerId,
            assignment.CareerName,
            assignment.Semester,
            assignment.Group,
            assignment.Shift,
            students.Length,
            assignment.UpdatedAt ?? assignment.CreatedAt);

        return new(RosterOperationStatus.Ok, new TutorOwnRosterResponse(
            period.Id, period.Label, window, assignmentDto, students, careers));
    }

    public async Task<RosterOperationResult<TutorRosterItemResponse>> UpdateTutorOwnGroupAsync(
        UpdateTutorGroupRequest request, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(request.PeriodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var careerName = request.CareerName.Trim();
        var group = request.Group.Trim().ToUpperInvariant();
        var shift = TutorRosterExcelParser.NormalizeShift(request.Shift);

        if (string.IsNullOrEmpty(careerName) || careerName.Length > 90)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa una carrera válida.");
        if (request.Semester is < 1 or > 12)
            return new(RosterOperationStatus.BadRequest, Message: "El semestre debe estar entre 1 y 12.");
        if (string.IsNullOrEmpty(group) || group.Length > 16)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa un grupo válido.");

        var careers = await tutoring.Careers.AsNoTracking().Where(c => !c.IsDeleted).ToListAsync(cancellationToken);
        var matchedCareer = MatchCareer(careers, careerName);

        var assignment = await tutoring.GroupAssignments
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == request.PeriodId && a.TeacherKey == teacherKey, cancellationToken);

        if (assignment is null)
        {
            assignment = new TutoringGroupAssignment
            {
                PeriodId = request.PeriodId,
                TeacherKey = teacherKey,
                CareerId = matchedCareer?.Id,
                CareerName = matchedCareer?.Name ?? careerName,
                Semester = request.Semester,
                Group = group,
                Shift = shift,
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            };
            tutoring.GroupAssignments.Add(assignment);
        }
        else
        {
            assignment.CareerId = matchedCareer?.Id;
            assignment.CareerName = matchedCareer?.Name ?? careerName;
            assignment.Semester = request.Semester;
            assignment.Group = group;
            assignment.Shift = shift;
            assignment.UpdatedBy = actorEmail;
            assignment.UpdatedIp = actorIp;
        }

        await tutoring.SaveChangesAsync(cancellationToken);

        var studentCount = await tutoring.GroupStudents.AsNoTracking()
            .CountAsync(s => !s.IsDeleted && s.AssignmentId == assignment.Id, cancellationToken);
        var user = await tutoring.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.DocenteClave == teacherKey, cancellationToken);

        return new(RosterOperationStatus.Ok, new TutorRosterItemResponse(
            assignment.Id, assignment.PeriodId, assignment.TeacherKey,
            user?.Email ?? actorEmail, user?.Name ?? teacherKey, user?.Role ?? "User",
            assignment.CareerId, assignment.CareerName, assignment.Semester, assignment.Group, assignment.Shift,
            studentCount, assignment.UpdatedAt ?? assignment.CreatedAt));
    }

    public async Task<RosterOperationResult<RosterImportResponse>> ImportStudentsExcelAsync(
        int periodId, Stream fileStream, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(periodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var (rows, parseErrors) = TutorRosterExcelParser.ParseStudents(fileStream);
        var errors = parseErrors.ToList();
        if (rows.Count == 0 && errors.Count == 0)
            return new(RosterOperationStatus.BadRequest, Message: "El archivo Excel no contiene alumnos para importar.");

        var assignment = await tutoring.GroupAssignments
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == periodId && a.TeacherKey == teacherKey, cancellationToken);

        var firstWithMeta = rows.FirstOrDefault(r => !string.IsNullOrEmpty(r.CareerName) || r.Semester.HasValue || !string.IsNullOrEmpty(r.Group));
        if (assignment is null)
        {
            if (firstWithMeta is null)
                return new(RosterOperationStatus.BadRequest, Message: "Primero guarda los datos de tu grupo (carrera, semestre y grupo) antes de cargar la lista de alumnos.");

            var careers = await tutoring.Careers.AsNoTracking().Where(c => !c.IsDeleted).ToListAsync(cancellationToken);
            var matchedCareer = MatchCareer(careers, firstWithMeta.CareerName ?? "");
            assignment = new TutoringGroupAssignment
            {
                PeriodId = periodId,
                TeacherKey = teacherKey,
                CareerId = matchedCareer?.Id,
                CareerName = matchedCareer?.Name ?? firstWithMeta.CareerName ?? "Sin especificar",
                Semester = firstWithMeta.Semester ?? 1,
                Group = firstWithMeta.Group ?? "A",
                Shift = firstWithMeta.Shift,
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            };
            tutoring.GroupAssignments.Add(assignment);
            await tutoring.SaveChangesAsync(cancellationToken);
        }
        else if (firstWithMeta is not null)
        {
            // Si el archivo trae datos de grupo y la asignación tenía valores por defecto, los enriquece
            if (assignment.CareerName == "Sin especificar" && !string.IsNullOrEmpty(firstWithMeta.CareerName))
            {
                var careers = await tutoring.Careers.AsNoTracking().Where(c => !c.IsDeleted).ToListAsync(cancellationToken);
                var matchedCareer = MatchCareer(careers, firstWithMeta.CareerName);
                assignment.CareerId = matchedCareer?.Id;
                assignment.CareerName = matchedCareer?.Name ?? firstWithMeta.CareerName;
            }
            if (!string.IsNullOrEmpty(firstWithMeta.Shift) && string.IsNullOrEmpty(assignment.Shift))
                assignment.Shift = firstWithMeta.Shift;
            if (!string.IsNullOrEmpty(firstWithMeta.Group) && assignment.Group == "A")
                assignment.Group = firstWithMeta.Group;
            if (firstWithMeta.Semester.HasValue && assignment.Semester == 1)
                assignment.Semester = firstWithMeta.Semester.Value;
        }

        // Reemplazo limpio (soft delete de lista previa)
        var now = clock.GetUtcNow();
        var existing = await tutoring.GroupStudents
            .Where(s => s.AssignmentId == assignment.Id && !s.IsDeleted)
            .ToListAsync(cancellationToken);
        foreach (var prev in existing)
        {
            prev.IsDeleted = true;
            prev.DeletedAt = now;
            prev.DeletedBy = actorEmail;
            prev.DeletedIp = actorIp;
        }
        await tutoring.SaveChangesAsync(cancellationToken);

        var created = 0;
        var skipped = errors.Count;
        var seenMatriculas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var masterBatch = new List<(string Matricula, string FullName, string? Sex)>();

        foreach (var row in rows)
        {
            if (!seenMatriculas.Add(row.Matricula))
            {
                errors.Add(new(row.RowNumber, $"Matrícula duplicada en el archivo: {row.Matricula}."));
                skipped++;
                continue;
            }

            tutoring.GroupStudents.Add(new TutoringGroupStudent
            {
                AssignmentId = assignment.Id,
                ListNumber = row.ListNumber,
                Matricula = row.Matricula,
                FullName = row.FullName,
                Sex = row.Sex,
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            });
            masterBatch.Add((row.Matricula, row.FullName, row.Sex));
            created++;
        }

        await UpsertMasterStudentsAsync(assignment, masterBatch, actorEmail, actorIp, cancellationToken);
        await tutoring.SaveChangesAsync(cancellationToken);
        return new(RosterOperationStatus.Ok, new RosterImportResponse(created, 0, skipped, errors));
    }

    public async Task<RosterOperationResult<GroupStudentRowResponse>> UpsertGroupStudentAsync(
        UpsertGroupStudentRequest request, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var period = await FindPeriodAsync(request.PeriodId, cancellationToken);
        if (period is null)
            return new(RosterOperationStatus.NotFound, Message: "El periodo académico solicitado no existe.");

        var window = EvaluateEditWindow(period.Id, period.Label);
        if (!window.IsEditable)
            return new(RosterOperationStatus.Forbidden, Message: window.Message);

        var assignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == request.PeriodId && a.TeacherKey == teacherKey, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.BadRequest, Message: "Primero guarda los datos de tu grupo antes de registrar alumnos.");

        var matricula = request.Matricula.Trim().ToUpperInvariant();
        var fullName = request.FullName.Trim();
        var sex = TutorRosterExcelParser.NormalizeSex(request.Sex);

        if (request.ListNumber <= 0)
            return new(RosterOperationStatus.BadRequest, Message: "El número de lista debe ser mayor a 0.");
        if (string.IsNullOrEmpty(matricula) || matricula.Length > 32)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa una matrícula válida.");
        if (string.IsNullOrEmpty(fullName) || fullName.Length > 160)
            return new(RosterOperationStatus.BadRequest, Message: "Ingresa el nombre completo del alumno.");
        if (!string.IsNullOrWhiteSpace(request.Sex) && sex is null)
            return new(RosterOperationStatus.BadRequest, Message: "El sexo debe ser H o M.");

        TutoringGroupStudent? entity = null;
        if (request.Id.HasValue)
        {
            entity = await tutoring.GroupStudents
                .FirstOrDefaultAsync(s => s.Id == request.Id.Value && s.AssignmentId == assignment.Id && !s.IsDeleted, cancellationToken);
            if (entity is null)
                return new(RosterOperationStatus.NotFound, Message: "El alumno seleccionado no pertenece a tu grupo.");
        }

        var duplicate = await tutoring.GroupStudents.AsNoTracking()
            .AnyAsync(s => !s.IsDeleted && s.AssignmentId == assignment.Id && s.Matricula == matricula
                && (entity == null || s.Id != entity.Id), cancellationToken);
        if (duplicate)
            return new(RosterOperationStatus.BadRequest, Message: $"La matrícula {matricula} ya está registrada en tu grupo.");

        if (entity is null)
        {
            entity = new TutoringGroupStudent
            {
                AssignmentId = assignment.Id,
                ListNumber = request.ListNumber,
                Matricula = matricula,
                FullName = fullName,
                Sex = sex,
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            };
            tutoring.GroupStudents.Add(entity);
        }
        else
        {
            entity.ListNumber = request.ListNumber;
            entity.Matricula = matricula;
            entity.FullName = fullName;
            entity.Sex = sex;
            entity.UpdatedBy = actorEmail;
            entity.UpdatedIp = actorIp;
        }

        await UpsertMasterStudentsAsync(assignment, [(matricula, fullName, sex)], actorEmail, actorIp, cancellationToken);
        await tutoring.SaveChangesAsync(cancellationToken);
        return new(RosterOperationStatus.Ok, new GroupStudentRowResponse(
            entity.Id, entity.ListNumber, entity.Matricula, entity.FullName, entity.Sex));
    }

    public async Task<RosterOperationResult<object>> RemoveGroupStudentAsync(
        Guid studentId, string teacherKey, string actorEmail, string actorIp, CancellationToken cancellationToken)
    {
        var student = await tutoring.GroupStudents
            .FirstOrDefaultAsync(s => s.Id == studentId && !s.IsDeleted, cancellationToken);
        if (student is null)
            return new(RosterOperationStatus.NotFound, Message: "El alumno no existe en la lista.");

        var assignment = await tutoring.GroupAssignments.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == student.AssignmentId && !a.IsDeleted && a.TeacherKey == teacherKey, cancellationToken);
        if (assignment is null)
            return new(RosterOperationStatus.Forbidden, Message: "No tienes permiso para modificar alumnos de otro grupo.");

        var period = await FindPeriodAsync(assignment.PeriodId, cancellationToken);
        if (period is not null)
        {
            var window = EvaluateEditWindow(period.Id, period.Label);
            if (!window.IsEditable)
                return new(RosterOperationStatus.Forbidden, Message: window.Message);
        }

        student.IsDeleted = true;
        student.DeletedAt = clock.GetUtcNow();
        student.DeletedBy = actorEmail;
        student.DeletedIp = actorIp;
        await tutoring.SaveChangesAsync(cancellationToken);
        return new(RosterOperationStatus.Ok);
    }

    public (byte[] Content, string FileName)? ReadTemplateFile(bool forTutors)
    {
        var templatesDir = configuration["Compliance:TemplatesPath"]?.Trim();
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(templatesDir))
            candidates.Add(templatesDir);
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "templates"));
        candidates.Add(Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "docs", "formats", "templates")));
        candidates.Add(Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "docs", "formats", "templates")));

        var fileName = forTutors ? "Asigancion de tutores.xlsx" : "Lista de alumnos del tutor.xlsx";
        var downloadName = forTutors ? "Asignacion_de_tutores.xlsx" : "Lista_de_alumnos_del_tutor.xlsx";

        foreach (var dir in candidates)
        {
            var full = Path.Combine(dir, fileName);
            if (File.Exists(full))
                return (File.ReadAllBytes(full), downloadName);
        }
        return null;
    }

    public RosterEditWindowResponse EvaluateEditWindow(int periodId, string periodLabel)
    {
        var months = AcademicPeriodService.GetReportMonths(periodId, periodLabel);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

        if (months.Length == 0)
            return new(true, today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                today.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "Ventana de edición abierta.");

        var start = months[0];
        var end = start.AddMonths(1).AddDays(-1);
        var isEditable = today <= end;
        var message = isEditable
            ? $"Edición habilitada durante el primer mes del periodo (hasta el {end:dd/MM/yyyy})."
            : $"La ventana de edición del primer mes cerró el {end:dd/MM/yyyy}. Las listas están en modo solo lectura.";

        return new(isEditable, start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), message);
    }

    private async Task<(bool Created, TutoringGroupAssignment? Assignment, User? User, string? Error)> UpsertSingleTutorAsync(
        int periodId,
        Guid? assignmentId,
        string email,
        string fullName,
        string careerName,
        short semester,
        string group,
        string? shift,
        List<AcademicCareer> careers,
        string actorEmail,
        string actorIp,
        CancellationToken cancellationToken)
    {
        var user = await tutoring.Users
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email || u.Username.ToLower() == email, cancellationToken);

        var teacherKey = user?.DocenteClave;
        if (string.IsNullOrWhiteSpace(teacherKey))
            teacherKey = await ResolveOrGenerateTeacherKeyAsync(email, fullName, cancellationToken);

        if (user is null)
        {
            user = new User
            {
                Username = email,
                Email = email,
                Password = null,
                Name = fullName.Length > 160 ? fullName[..160] : fullName,
                Role = "User",
                DocenteClave = teacherKey,
                IsActive = true,
                CreatedAt = clock.GetUtcNow()
            };
            tutoring.Users.Add(user);
        }
        else
        {
            if (string.Equals(user.Role, AuthService.DefaultRole, StringComparison.Ordinal))
                user.Role = "User"; // Promueve Pending -> User; conserva Admin si ya lo era
            if (string.IsNullOrWhiteSpace(user.DocenteClave))
                user.DocenteClave = teacherKey;
            if (!string.IsNullOrWhiteSpace(fullName))
                user.Name = fullName.Length > 160 ? fullName[..160] : fullName;
            user.IsActive = true;
        }

        var matchedCareer = MatchCareer(careers, careerName);
        var resolvedCareerName = matchedCareer?.Name ?? (careerName.Length > 90 ? careerName[..90] : careerName);
        var resolvedGroup = group.Length > 16 ? group[..16] : group;

        TutoringGroupAssignment? assignment = null;
        if (assignmentId.HasValue)
        {
            assignment = await tutoring.GroupAssignments
                .FirstOrDefaultAsync(a => a.Id == assignmentId.Value && !a.IsDeleted, cancellationToken);
        }
        assignment ??= await tutoring.GroupAssignments
            .FirstOrDefaultAsync(a => !a.IsDeleted && a.PeriodId == periodId && a.TeacherKey == teacherKey, cancellationToken);

        var created = assignment is null;
        if (assignment is null)
        {
            assignment = new TutoringGroupAssignment
            {
                PeriodId = periodId,
                TeacherKey = teacherKey,
                CareerId = matchedCareer?.Id,
                CareerName = resolvedCareerName,
                Semester = semester,
                Group = resolvedGroup,
                Shift = shift,
                CreatedBy = actorEmail,
                CreatedIp = actorIp
            };
            tutoring.GroupAssignments.Add(assignment);
        }
        else
        {
            assignment.CareerId = matchedCareer?.Id;
            assignment.CareerName = resolvedCareerName;
            assignment.Semester = semester;
            assignment.Group = resolvedGroup;
            assignment.Shift = shift;
            assignment.UpdatedBy = actorEmail;
            assignment.UpdatedIp = actorIp;
        }

        await tutoring.SaveChangesAsync(cancellationToken);
        return (created, assignment, user, null);
    }

    private async Task<string> ResolveOrGenerateTeacherKeyAsync(string email, string fullName, CancellationToken cancellationToken)
    {
        var usedKeys = (await tutoring.Users.AsNoTracking()
            .Where(u => u.DocenteClave != null)
            .Select(u => u.DocenteClave!)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Generar clave única interna T0001..T9999 (<= 5 chars)
        for (var i = 1; i <= 9999; i++)
        {
            var candidate = $"T{i:0000}";
            if (!usedKeys.Contains(candidate))
                return candidate;
        }

        throw new InvalidOperationException("No hay claves de docente disponibles.");
    }

    private async Task UpsertMasterStudentsAsync(
        TutoringGroupAssignment assignment,
        IReadOnlyList<(string Matricula, string FullName, string? Sex)> students,
        string actorEmail,
        string actorIp,
        CancellationToken cancellationToken)
    {
        if (students.Count == 0)
            return;

        var normalized = students
            .Select(s => (Matricula: s.Matricula.Trim().ToUpperInvariant(), FullName: s.FullName.Trim(), s.Sex))
            .Where(s => s.Matricula.Length > 0 && s.Matricula.Length <= 32)
            .GroupBy(s => s.Matricula, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .ToArray();
        if (normalized.Length == 0)
            return;

        var keys = normalized.Select(s => s.Matricula).ToArray();
        var existing = await tutoring.Students
            .Where(s => keys.Contains(s.Matricula))
            .ToDictionaryAsync(s => s.Matricula, StringComparer.OrdinalIgnoreCase, cancellationToken);

        int? validCareerId = null;
        if (assignment.CareerId is > 0
            && await tutoring.Careers.AsNoTracking().AnyAsync(c => !c.IsDeleted && c.Id == assignment.CareerId.Value, cancellationToken))
        {
            validCareerId = assignment.CareerId.Value;
        }

        foreach (var entry in normalized)
        {
            var (firstName, lastNames) = SplitFullName(entry.FullName);
            if (existing.TryGetValue(entry.Matricula, out var master))
            {
                var changed = false;
                if (!string.IsNullOrWhiteSpace(firstName) && (master.FirstName != firstName || master.LastNames != lastNames))
                {
                    master.FirstName = firstName;
                    master.LastNames = lastNames;
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(entry.Sex) && master.Sex != entry.Sex)
                {
                    master.Sex = entry.Sex;
                    changed = true;
                }
                if (validCareerId.HasValue && master.CareerId != validCareerId)
                {
                    master.CareerId = validCareerId;
                    changed = true;
                }
                if (assignment.Semester > 0 && master.Semester != assignment.Semester)
                {
                    master.Semester = assignment.Semester;
                    changed = true;
                }
                if (master.IsDeleted)
                {
                    master.IsDeleted = false;
                    master.DeletedAt = null;
                    master.DeletedBy = null;
                    master.DeletedIp = null;
                    master.Status = "Activo";
                    changed = true;
                }
                if (changed)
                {
                    master.UpdatedBy = actorEmail;
                    master.UpdatedIp = actorIp;
                }
            }
            else
            {
                tutoring.Students.Add(new TutoringStudent
                {
                    Matricula = entry.Matricula,
                    FirstName = firstName.Length > 0 ? firstName : entry.Matricula,
                    LastNames = lastNames,
                    Sex = entry.Sex,
                    CareerId = validCareerId,
                    Semester = assignment.Semester > 0 ? assignment.Semester : null,
                    Status = "Activo",
                    CreatedBy = actorEmail,
                    CreatedIp = actorIp
                });
            }
        }
    }

    private static (string FirstName, string LastNames) SplitFullName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return ("", "");
        if (parts.Length == 1)
            return (Truncate(parts[0], 120), "");
        if (parts.Length == 2)
            return (Truncate(parts[0], 120), Truncate(parts[1], 120));

        var firstName = string.Join(' ', parts[..^2]);
        var lastNames = string.Join(' ', parts[^2..]);
        return (Truncate(firstName, 120), Truncate(lastNames, 120));
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    private Task<AcademicPeriod?> FindPeriodAsync(int periodId, CancellationToken cancellationToken) =>
        tutoring.AcademicPeriods.AsNoTracking().FirstOrDefaultAsync(p => !p.IsDeleted && p.Id == periodId, cancellationToken);

    private async Task<IReadOnlyList<TutorRosterCareerOption>> LoadCareersAsync(CancellationToken cancellationToken) =>
        await tutoring.Careers.AsNoTracking()
            .Where(c => !c.IsDeleted && c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new TutorRosterCareerOption(c.Id, c.Name))
            .ToArrayAsync(cancellationToken);

    private static AcademicCareer? MatchCareer(List<AcademicCareer> careers, string careerName)
    {
        var norm = NormalizeForMatch(careerName);
        if (string.IsNullOrEmpty(norm)) return null;
        return careers.FirstOrDefault(c =>
            NormalizeForMatch(c.Name) == norm
            || NormalizeForMatch(c.ShortName ?? "") == norm
            || NormalizeForMatch(c.Name).Contains(norm, StringComparison.Ordinal));
    }

    private static string NormalizeForMatch(string raw)
    {
        var decomposed = string.Join(' ', raw.Trim().ToLowerInvariant()
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
