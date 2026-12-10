using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Referrals;

public sealed partial class ReferralDirectory(MainDbContext main, TecNMDbContext tutoring)
{
    [GeneratedRegex(@"^[A-Z]?[0-9]{8}$", RegexOptions.CultureInvariant)]
    private static partial Regex EnrollmentPattern();

    internal static string? NormalizeEnrollment(string? input)
    {
        var value = input?.Trim().ToUpperInvariant();
        return value is not null && EnrollmentPattern().IsMatch(value) ? value : null;
    }

    public async Task<StudentPreview?> FindStudentAsync(string input, CancellationToken cancellationToken)
    {
        var enrollment = NormalizeEnrollment(input);
        if (enrollment is null)
            return null;

        var fromMain = await StudentProfiles(main.Students.Where(student => student.IsEnrolled
            && student.EnrollmentNumber == enrollment)).SingleOrDefaultAsync(cancellationToken);
        if (fromMain is not null)
            return fromMain;

        // Respaldo autónomo: consultar la lista de alumnos cargada por el tutor en tutoring_group_students
        return await (
            from student in tutoring.GroupStudents.AsNoTracking()
            join assignment in tutoring.GroupAssignments.AsNoTracking() on student.AssignmentId equals assignment.Id
            where !student.IsDeleted && !assignment.IsDeleted && student.Matricula == enrollment
            orderby assignment.PeriodId descending
            select new StudentPreview(student.Matricula, student.FullName, assignment.CareerName, assignment.Semester))
            .FirstOrDefaultAsync(cancellationToken);
    }

    internal IQueryable<StudentPreview> StudentProfiles(IQueryable<Student> students) =>
        from student in students
        join career in main.Careers on student.CareerId equals career.Id
        select new StudentPreview(student.EnrollmentNumber, student.FirstName + " " + student.LastNames,
            career.Name, student.Semester);

    public async Task<IReadOnlyList<TeacherDirectoryItem>> SearchTeachersAsync(
        string? query, CancellationToken cancellationToken)
    {
        var term = query?.Trim().ToLowerInvariant() ?? "";
        var teachers = main.Teachers.Where(teacher => teacher.IsActive
            && (teacher.Key.ToLower().Contains(term)
                || (teacher.FirstName + " " + teacher.LastNames).ToLower().Contains(term)));

        var fromMain = await (from teacher in teachers
                              join department in main.Departments on teacher.DepartmentId equals department.Id into departments
                              from department in departments.DefaultIfEmpty()
                              orderby teacher.FirstName, teacher.LastNames, teacher.Key
                              select new TeacherDirectoryItem(teacher.Key, teacher.FirstName + " " + teacher.LastNames,
                                  department == null ? null : department.Name))
            .Take(8).ToListAsync(cancellationToken);

        if (fromMain.Count > 0)
            return fromMain;

        // Respaldo autónomo: consultar tutores autorizados en users cuando docentes de tecnm_main está vacío
        return await tutoring.Users.AsNoTracking()
            .Where(u => u.IsActive && u.DocenteClave != null
                && (u.DocenteClave.ToLower().Contains(term) || u.Name.ToLower().Contains(term)))
            .OrderBy(u => u.Name)
            .ThenBy(u => u.DocenteClave)
            .Take(8)
            .Select(u => new TeacherDirectoryItem(u.DocenteClave!, u.Name, null))
            .ToListAsync(cancellationToken);
    }
}
