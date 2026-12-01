namespace TecNM.Api.Modules.Referrals;

public sealed record StudentPreview(string Matricula, string FullName, string Career, int Semester);
public sealed record TeacherDirectoryItem(string Clave, string FullName, string? Department);
public sealed record ReferralFilters(int? PeriodoId, string? SupportArea, string? ReferralReason,
    string? Status, string? TutorClave);
public sealed record ReferralRequest(string? Matricula, string? DetectionSource, string? DetectedByTeacherName,
    string? SupportArea, string? ReferralReason, string? Observations, int? PeriodoId, Guid? RequestId);
public sealed record ReferralStatusRequest(string? Status, string? CoordinatorNotes, string? ExpectedStatus, bool OnlyIfNew);

public sealed record ReferralResponse(Guid Id, int PeriodoId, string Matricula, string StudentName,
    string StudentCareer, int StudentSemester, string TutorClave, string? TutorName, string DetectionSource,
    string? DetectedByTeacherName, string SupportArea, string ReferralReason, string? Observations,
    string? CoordinatorNotes, string Status, bool IsDeleted, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt);

public sealed record ReferralActor(string Email, string Ip, string? TeacherKey);
public enum ReferralOutcome { Created, Saved, NotFound, Invalid, Conflict }
public sealed record ReferralResult(ReferralOutcome Outcome, ReferralResponse? Referral = null, string? Message = null);
