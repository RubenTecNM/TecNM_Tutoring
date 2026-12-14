using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.Metrics;

internal static class AcademicSubjectCatalog
{
    internal static async Task<Dictionary<string, AcademicSubject>> ResolveAsync(
        TecNMDbContext tutoring, string[] keys, CancellationToken cancellationToken)
    {
        if (keys.Length == 0)
            return [];

        var matches = await tutoring.Subjects.AsNoTracking()
            .Where(subject => !subject.IsDeleted && (keys.Contains(subject.Key) || keys.Contains(subject.OfficialCode)))
            .ToListAsync(cancellationToken);
        var catalog = matches.ToDictionary(subject => subject.Key);
        foreach (var alias in matches.GroupBy(subject => subject.OfficialCode).Where(group => group.Count() == 1))
            catalog.TryAdd(alias.Key, alias.Single());
        return catalog;
    }
}
