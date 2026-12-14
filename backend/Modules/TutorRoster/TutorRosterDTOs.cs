namespace TecNM.Api.Modules.TutorRoster;

public sealed record RosterEditWindowResponse(
    bool IsEditable,
    string WindowStart,
    string WindowEnd,
    string Message);

public sealed record TutorRosterItemResponse(
    Guid UserId,
    Guid? AssignmentId,
    int PeriodId,
    string TeacherKey,
    string Email,
    string FullName,
    string UserRole,
    int? CareerId,
    string CareerName,
    short? Semester,
    string Group,
    string? Shift,
    int StudentCount,
    bool HasGroupAssigned,
    DateTimeOffset? UpdatedAt);

public sealed record PendingUserRosterItemResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    DateTimeOffset CreatedAt);

public sealed record PendingUserRejectionItemResponse(
    Guid Id,
    Guid UserId,
    string Email,
    string FullName,
    string Reason,
    DateTimeOffset RejectedAt,
    string RejectedBy);

public sealed record RejectPendingUserRequest(string? Reason);

public sealed record PeriodResetStatusResponse(
    bool PeriodConcludedOrFinalized,
    bool CoordinatorFinalized,
    DateTimeOffset? FinalizedAt,
    bool AllReportsSubmitted,
    int CompletedDeliveries,
    int TotalExpectedDeliveries,
    int ActiveAssignmentsCount,
    bool CanReset,
    string Message);

public sealed record PeriodResetResultResponse(
    int PeriodId,
    int UnlinkedAssignmentsCount,
    int AuthorizedTutorsCount,
    string Message);

public sealed record TutorRosterCareerOption(int Id, string Name);

public sealed record UserSignatureResponse(
    bool HasSignature,
    string? ContentType,
    DateTimeOffset? UpdatedAt,
    string? DataUrl);

public sealed record CoordinatorTutorRosterResponse(
    int PeriodId,
    string PeriodLabel,
    string SemesterParity,
    IReadOnlyList<short> AllowedSemesters,
    RosterEditWindowResponse EditWindow,
    IReadOnlyList<TutorRosterItemResponse> Tutors,
    IReadOnlyList<PendingUserRosterItemResponse> Reviewers,
    IReadOnlyList<PendingUserRosterItemResponse> PendingUsers,
    IReadOnlyList<PendingUserRejectionItemResponse> RejectionHistory,
    IReadOnlyList<TutorRosterCareerOption> Careers,
    PeriodResetStatusResponse ResetStatus);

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
    string FirstNames,
    string PaternalLastName,
    string MaternalLastName,
    string FullName,
    string? Sex,
    bool IsRepeatingSemester);

public sealed record GroupSubjectRowResponse(
    Guid Id,
    int SubjectOrder,
    string SubjectCode,
    string SubjectName,
    string TeacherName);

public sealed record UpsertGroupSubjectRequest(
    Guid? Id,
    int PeriodId,
    string SubjectCode,
    string SubjectName,
    string TeacherName);

public sealed record SubjectCopySourceResponse(
    Guid AssignmentId,
    int PeriodId,
    string PeriodLabel,
    string CareerName,
    short Semester,
    string Group,
    int SubjectCount);

public sealed record CopyGroupSubjectsRequest(
    int TargetPeriodId,
    Guid SourceAssignmentId);

public sealed record CopyGroupSubjectsResponse(
    int CopiedCount,
    int SkippedDuplicatesCount,
    int SkippedByLimitCount,
    int TotalSubjects,
    string Message,
    IReadOnlyList<GroupSubjectRowResponse> Subjects);

public sealed record TutorOwnRosterResponse(
    int PeriodId,
    string PeriodLabel,
    string SemesterParity,
    IReadOnlyList<short> AllowedSemesters,
    RosterEditWindowResponse EditWindow,
    TutorRosterItemResponse? Assignment,
    IReadOnlyList<GroupStudentRowResponse> Students,
    IReadOnlyList<GroupSubjectRowResponse> Subjects,
    int MaxSubjects,
    IReadOnlyList<SubjectCopySourceResponse> SubjectCopySources,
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
    string Matricula,
    string FirstNames,
    string PaternalLastName,
    string MaternalLastName,
    string? Sex,
    bool IsRepeatingSemester);

public sealed record RosterImportRowError(int RowNumber, string Message);

public sealed record RosterImportResponse(
    int CreatedCount,
    int UpdatedCount,
    int SkippedCount,
    IReadOnlyList<RosterImportRowError> Errors);

public enum RosterOperationStatus { Ok, BadRequest, Conflict, Forbidden, NotFound }

public sealed record RosterOperationResult<T>(
    RosterOperationStatus Status,
    T? Data = default,
    string? Message = null);
