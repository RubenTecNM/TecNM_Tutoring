using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Referrals;

public sealed partial class ReferralDirectory(TecNMDbContext tutoring)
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

        var master = await (
            from student in tutoring.Students.AsNoTracking()
            join career in tutoring.Careers.AsNoTracking() on student.CareerId equals career.Id into careers
            from career in careers.DefaultIfEmpty()
            where !student.IsDeleted && student.Matricula == enrollment
            select new StudentPreview(
                student.Matricula,
                string.IsNullOrWhiteSpace(student.LastNames) ? student.FirstName : (student.FirstName + " " + student.LastNames).Trim(),
                career != null ? career.Name : "",
                student.Semester ?? 0)
        ).SingleOrDefaultAsync(cancellationToken);

        if (master is not null)
            return master;

        return await (
            from student in tutoring.GroupStudents.AsNoTracking()
            join assignment in tutoring.GroupAssignments.AsNoTracking() on student.AssignmentId equals assignment.Id
            where !student.IsDeleted && !assignment.IsDeleted && student.Matricula == enrollment
            orderby assignment.PeriodId descending, student.UpdatedAt descending
            select new StudentPreview(student.Matricula, student.FullName, assignment.CareerName, assignment.Semester)
        ).FirstOrDefaultAsync(cancellationToken);
    }

    internal async Task<Dictionary<string, StudentPreview>> FindStudentsByEnrollmentsAsync(
        string[] enrollments, CancellationToken cancellationToken)
    {
        if (enrollments.Length == 0)
            return [];

        var result = await (
            from student in tutoring.Students.AsNoTracking()
            join career in tutoring.Careers.AsNoTracking() on student.CareerId equals career.Id into careers
            from career in careers.DefaultIfEmpty()
            where !student.IsDeleted && enrollments.Contains(student.Matricula)
            select new StudentPreview(
                student.Matricula,
                string.IsNullOrWhiteSpace(student.LastNames) ? student.FirstName : (student.FirstName + " " + student.LastNames).Trim(),
                career != null ? career.Name : "",
                student.Semester ?? 0)
        ).ToDictionaryAsync(item => item.Matricula, StringComparer.OrdinalIgnoreCase, cancellationToken);

        var missing = enrollments.Where(code => !result.ContainsKey(code)).ToArray();
        if (missing.Length > 0)
        {
            var fallback = await (
                from student in tutoring.GroupStudents.AsNoTracking()
                join assignment in tutoring.GroupAssignments.AsNoTracking() on student.AssignmentId equals assignment.Id
                where !student.IsDeleted && !assignment.IsDeleted && missing.Contains(student.Matricula)
                orderby assignment.PeriodId descending, student.UpdatedAt descending
                select new StudentPreview(student.Matricula, student.FullName, assignment.CareerName, assignment.Semester)
            ).ToListAsync(cancellationToken);

            foreach (var group in fallback.GroupBy(item => item.Matricula, StringComparer.OrdinalIgnoreCase))
                result.TryAdd(group.Key, group.First());
        }

        return result;
    }

    public async Task<IReadOnlyList<TeacherDirectoryItem>> SearchTeachersAsync(
        string? query, CancellationToken cancellationToken)
    {
        var term = query?.Trim().ToLowerInvariant() ?? "";
        return await tutoring.Users.AsNoTracking()
            .Where(user => user.IsActive && user.DocenteClave != null
                && (user.DocenteClave.ToLower().Contains(term) || user.Name.ToLower().Contains(term)))
            .OrderBy(user => user.Name).ThenBy(user => user.DocenteClave)
            .Select(user => new TeacherDirectoryItem(user.DocenteClave!, user.Name, null))
            .Take(8)
            .ToListAsync(cancellationToken);
    }
}
