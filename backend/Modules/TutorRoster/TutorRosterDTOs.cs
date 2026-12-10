namespace TecNM.Api.Modules.TutorRoster;

public sealed record RosterEditWindowResponse(
    bool IsEditable,
    string WindowStart,
    string WindowEnd,
    string Message);

public sealed record TutorRosterItemResponse(
    Guid AssignmentId,
    int PeriodId,
    string TeacherKey,
    string Email,
    string FullName,
    string UserRole,
    int? CareerId,
    string CareerName,
    short Semester,
    string Group,
    string? Shift,
    int StudentCount,
    DateTimeOffset? UpdatedAt);

public sealed record TutorRosterCareerOption(int Id, string Name);

public sealed record CoordinatorTutorRosterResponse(
    int PeriodId,
    string PeriodLabel,
    RosterEditWindowResponse EditWindow,
    IReadOnlyList<TutorRosterItemResponse> Tutors,
    IReadOnlyList<TutorRosterCareerOption> Careers);

public sealed record UpsertCoordinatorTutorRequest(
    Guid? AssignmentId,
    int PeriodId,
    string Email,
    string FullName,
    string CareerName,
    short Semester,
    string Group,
    string? Shift);

public sealed record GroupStudentRowResponse(
    Guid Id,
    int ListNumber,
    string Matricula,
    string FullName,
    string? Sex);

public sealed record TutorOwnRosterResponse(
    int PeriodId,
    string PeriodLabel,
    RosterEditWindowResponse EditWindow,
    TutorRosterItemResponse? Assignment,
    IReadOnlyList<GroupStudentRowResponse> Students,
    IReadOnlyList<TutorRosterCareerOption> Careers);

public sealed record UpdateTutorGroupRequest(
    int PeriodId,
    string CareerName,
    short Semester,
    string Group,
    string? Shift);

public sealed record UpsertGroupStudentRequest(
    Guid? Id,
    int PeriodId,
    int ListNumber,
    string Matricula,
    string FullName,
    string? Sex);

public sealed record RosterImportRowError(int RowNumber, string Message);

public sealed record RosterImportResponse(
    int CreatedCount,
    int UpdatedCount,
    int SkippedCount,
    IReadOnlyList<RosterImportRowError> Errors);

public enum RosterOperationStatus { Ok, BadRequest, Forbidden, NotFound }

public sealed record RosterOperationResult<T>(
    RosterOperationStatus Status,
    T? Data = default,
    string? Message = null);
