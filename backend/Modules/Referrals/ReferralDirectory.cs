using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Referrals;

public sealed partial class ReferralDirectory(MainDbContext main)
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
        return enrollment is null ? null
            : await StudentProfiles(main.Students.Where(student => student.IsEnrolled
                && student.EnrollmentNumber == enrollment)).SingleOrDefaultAsync(cancellationToken);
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

        return await (from teacher in teachers
                      join department in main.Departments on teacher.DepartmentId equals department.Id into departments
                      from department in departments.DefaultIfEmpty()
                      orderby teacher.FirstName, teacher.LastNames, teacher.Key
                      select new TeacherDirectoryItem(teacher.Key, teacher.FirstName + " " + teacher.LastNames,
                          department == null ? null : department.Name))
            .Take(8).ToListAsync(cancellationToken);
    }
}
