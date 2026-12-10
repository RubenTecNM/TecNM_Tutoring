using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TecNM.Api.Data;

namespace TecNM.Api.Modules.AcademicPeriods;

public sealed record AcademicPeriodItem(int Id, string Label, IReadOnlyList<DateOnly> ReportMonths);

public sealed class AcademicPeriodService(TecNMDbContext tutoring)
{
    public async Task<IReadOnlyList<AcademicPeriodItem>> ListAsync(CancellationToken cancellationToken)
    {
        var periods = await tutoring.AcademicPeriods.AsNoTracking()
            .Where(period => !period.IsDeleted && period.IsActive && period.Id > 0)
            .ToListAsync(cancellationToken);
        return periods.Select(period => new AcademicPeriodItem(period.Id, period.Label, GetReportMonths(period.Id, period.Label)))
            .OrderByDescending(period => period.ReportMonths.FirstOrDefault())
            .ThenByDescending(period => period.Id)
            .ToArray();
    }

    internal static DateOnly[] GetReportMonths(int periodId, string label)
    {
        var text = label.Trim();
        var start = Regex.Match(text, @"^(ene|feb|jul|ago)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var year = Regex.Match(text, @"\b20\d{2}\b");

        int firstMonth;
        int calendarYear;
        if (start.Success && int.TryParse(year.Value, CultureInfo.InvariantCulture, out calendarYear))
        {
            firstMonth = start.Value.ToLowerInvariant() is "ene" or "feb" ? 2 : 9;
        }
        else if (periodId / 10 is >= 2000 and <= 2099 && periodId % 10 is 1 or 2)
        {
            firstMonth = periodId % 10 == 1 ? 2 : 9;
            calendarYear = periodId / 10;
        }
        else
        {
            return [];
        }

        var firstDate = new DateOnly(calendarYear, firstMonth, 1);
        return Enumerable.Range(0, 5).Select(firstDate.AddMonths).ToArray();
    }
}
