using System.Text.Json;

namespace TecNM.Api.Modules.Metrics;

public sealed record CoordinatorWorkbookTab(string TabKey, string Label, string ExcelSheetName, bool IsCompleted, int RowVersion,
    IReadOnlyDictionary<string, object> PrefilledData, JsonElement TabPayload);

public sealed record CoordinatorWorkbook(string Id, int PeriodoId, string FormatKey, string Title, string TemplateFileName,
    string Status, decimal CompliancePercentage, uint RowVersion, IReadOnlyList<CoordinatorWorkbookTab> Tabs,
    DateTimeOffset? FinalizedAt, DateTimeOffset? UpdatedAt);

public sealed record SaveCoordinatorWorkbookTab(string? TabKey, int RowVersion, bool? MarkCompleted, JsonElement TabPayload);
