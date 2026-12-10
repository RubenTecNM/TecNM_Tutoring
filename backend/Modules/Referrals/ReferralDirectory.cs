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

        var matches = await (
            from student in tutoring.GroupStudents.AsNoTracking()
            join assignment in tutoring.GroupAssignments.AsNoTracking() on student.AssignmentId equals assignment.Id
            where !student.IsDeleted && !assignment.IsDeleted && enrollments.Contains(student.Matricula)
            orderby assignment.PeriodId descending, student.UpdatedAt descending
            select new StudentPreview(student.Matricula, student.FullName, assignment.CareerName, assignment.Semester)
        ).ToListAsync(cancellationToken);

        return matches
            .GroupBy(item => item.Matricula, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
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
