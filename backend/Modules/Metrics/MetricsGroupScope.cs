using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Metrics;

public sealed class MetricsGroupScope(TecNMDbContext tutoring)
{
    internal async Task<string[]?> ReadAsync(int periodId, string? teacherKey, CancellationToken cancellationToken)
    {
        if (teacherKey is null)
            return null;

        var roster = tutoring.GroupAssignments.AsNoTracking().Where(item => item.PeriodId == periodId);
        var groups = await roster.Where(item => !item.IsDeleted && item.TeacherKey == teacherKey)
            .Select(item => item.Group).Distinct().ToArrayAsync(cancellationToken);
        if (groups.Length == 0 && !await roster.AnyAsync(cancellationToken))
            return null;

        return groups.Select(Normalize).Where(group => group.Length > 0).Distinct().ToArray();
    }

    internal static bool Allows(string[]? groups, string group) =>
        groups is null || groups.Contains(Normalize(group));

    internal static IQueryable<TutoringFailureReport> Restrict(IQueryable<TutoringFailureReport> query, string[]? groups) =>
        groups is null ? query : query.Where(item =>
            groups.Contains(item.Group.ToUpper().Replace(" ", "").Replace("-", "").Replace("°", "").Replace("º", "")));

    private static string Normalize(string group) =>
        group.ToUpperInvariant().Replace(" ", "").Replace("-", "").Replace("°", "").Replace("º", "");
}
