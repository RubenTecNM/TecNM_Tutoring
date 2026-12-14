using Microsoft.EntityFrameworkCore;
using TecNM.Api.Core.Entities;

namespace TecNM.Api.Data;

public sealed class TecNMDbContext(DbContextOptions<TecNMDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<TutoringDeliverable> Deliverables => Set<TutoringDeliverable>();
    public DbSet<TutoringDeliverablePhoto> DeliverablePhotos => Set<TutoringDeliverablePhoto>();

    public DbSet<TutoringReferral> Referrals => Set<TutoringReferral>();

    public DbSet<TutoringFailureReport> FailureReports => Set<TutoringFailureReport>();

    public DbSet<TutoringUnitFailureTracking> UnitFailureTracking => Set<TutoringUnitFailureTracking>();

    public DbSet<TutoringDeliverySchedule> DeliverySchedules => Set<TutoringDeliverySchedule>();

    public DbSet<TutoringCoordinatorMatrixTab> CoordinatorMatrixTabs => Set<TutoringCoordinatorMatrixTab>();
    public DbSet<TutoringSemesterReport> SemesterReports => Set<TutoringSemesterReport>();
    public DbSet<TutoringGroupAssignment> GroupAssignments => Set<TutoringGroupAssignment>();
    public DbSet<TutoringGroupStudent> GroupStudents => Set<TutoringGroupStudent>();
    public DbSet<TutoringGroupSubject> GroupSubjects => Set<TutoringGroupSubject>();
    public DbSet<TutoringPendingUserRejection> PendingUserRejections => Set<TutoringPendingUserRejection>();
    public DbSet<TutoringAuditLog> AuditLogs => Set<TutoringAuditLog>();
    public DbSet<TutoringStudent> Students => Set<TutoringStudent>();
    public DbSet<AcademicPeriod> AcademicPeriods => Set<AcademicPeriod>();
    public DbSet<AcademicCareer> Careers => Set<AcademicCareer>();
    public DbSet<AcademicSubject> Subjects => Set<AcademicSubject>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var deliverable = modelBuilder.Entity<TutoringDeliverable>();
        deliverable.ToTable("tutoring_deliverables");
        deliverable.Property(item => item.CreatedBy).HasColumnName("created_by");
        deliverable.Property(item => item.CreatedIp).HasColumnName("created_ip");
        deliverable.Property(item => item.ReviewedAt).HasColumnName("reviewed_at");
        deliverable.Property(item => item.ReviewedBy).HasColumnName("reviewed_by");
        deliverable.Property(item => item.ReviewedIp).HasColumnName("reviewed_ip");
        deliverable.Property(item => item.VerifiedAt).HasColumnName("verified_at");
        deliverable.Property(item => item.VerifiedBy).HasColumnName("verified_by");
        deliverable.Property(item => item.VerifiedIp).HasColumnName("verified_ip");
        deliverable.Property(item => item.VerificationNotes).HasColumnName("verification_notes");
        deliverable.Property(item => item.CoordinatorSignedAt).HasColumnName("coordinator_signed_at");
        deliverable.Property(item => item.CoordinatorSignedBy).HasColumnName("coordinator_signed_by");
        deliverable.Property(item => item.CoordinatorSignedIp).HasColumnName("coordinator_signed_ip");
        deliverable.Property(item => item.Id).HasColumnName("id");
        deliverable.Property(item => item.TeacherKey).HasColumnName("docente_clave");
        deliverable.Property(item => item.PeriodId).HasColumnName("periodo_id");
        deliverable.Property(item => item.ReportType).HasColumnName("report_type");
        deliverable.Property(item => item.ReportingMonth).HasColumnName("reporting_month");
        deliverable.Property(item => item.Status).HasColumnName("status");
        deliverable.Property(item => item.DelayDays).HasColumnName("delay_days");
        deliverable.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        deliverable.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        deliverable.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        deliverable.Property(item => item.FormPayload).HasColumnName("form_payload").HasColumnType("jsonb");
        deliverable.Property(item => item.Version).IsRowVersion();
        deliverable.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        deliverable.Property(item => item.DeletedAt).HasColumnName("deleted_at");
        deliverable.Property(item => item.DeletedBy).HasColumnName("deleted_by");
        deliverable.Property(item => item.DeletedIp).HasColumnName("deleted_ip");

        var photo = modelBuilder.Entity<TutoringDeliverablePhoto>();
        photo.ToTable("tutoring_deliverable_photo_evidence");
        photo.Property(item => item.Id).HasColumnName("id");
        photo.Property(item => item.DeliverableId).HasColumnName("deliverable_id");
        photo.Property(item => item.FileName).HasColumnName("file_name");
        photo.Property(item => item.ContentType).HasColumnName("content_type");
        photo.Property(item => item.ContentHash).HasColumnName("content_hash");
        photo.Property(item => item.Content).HasColumnName("content");
        photo.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        photo.Property(item => item.CreatedBy).HasColumnName("created_by");
        photo.Property(item => item.CreatedIp).HasColumnName("created_ip");
        photo.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        photo.HasOne<TutoringDeliverable>().WithMany().HasForeignKey(item => item.DeliverableId);

        var schedule = modelBuilder.Entity<TutoringDeliverySchedule>();
        schedule.ToTable("tutoring_delivery_schedules");
        schedule.HasKey(item => item.PeriodId);
        schedule.Property(item => item.PeriodId).HasColumnName("periodo_id").ValueGeneratedNever();
        schedule.Property(item => item.DaysPayload).HasColumnName("days_payload").HasColumnType("jsonb");
        schedule.Property(item => item.CreatedBy).HasColumnName("created_by");
        schedule.Property(item => item.CreatedIp).HasColumnName("created_ip");
        schedule.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        schedule.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        schedule.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        schedule.Property(item => item.Version).IsRowVersion();

        var referral = modelBuilder.Entity<TutoringReferral>();
        referral.ToTable("tutoring_referrals");
        referral.Property(item => item.Id).HasColumnName("id");
        referral.Property(item => item.RequestId).HasColumnName("request_id");
        referral.Property(item => item.PeriodId).HasColumnName("periodo_id");
        referral.Property(item => item.EnrollmentNumber).HasColumnName("matricula");
        referral.Property(item => item.TutorKey).HasColumnName("tutor_clave");
        referral.Property(item => item.DetectionSource).HasColumnName("detection_source");
        referral.Property(item => item.DetectedByTeacherName).HasColumnName("detected_by_teacher_name");
        referral.Property(item => item.SupportArea).HasColumnName("support_area");
        referral.Property(item => item.ReferralReason).HasColumnName("referral_reason");
        referral.Property(item => item.Observations).HasColumnName("observations");
        referral.Property(item => item.CoordinatorNotes).HasColumnName("coordinator_notes");
        referral.Property(item => item.Status).HasColumnName("status");
        referral.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        referral.Property(item => item.CreatedBy).HasColumnName("created_by");
        referral.Property(item => item.CreatedIp).HasColumnName("created_ip");
        referral.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        referral.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        referral.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        referral.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        referral.Property(item => item.DeletedAt).HasColumnName("deleted_at");
        referral.Property(item => item.DeletedBy).HasColumnName("deleted_by");
        referral.Property(item => item.DeletedIp).HasColumnName("deleted_ip");
        referral.Property(item => item.Version).IsRowVersion();

        var report = modelBuilder.Entity<TutoringFailureReport>();
        report.ToTable("tutoring_failure_reports");
        report.Property(item => item.Id).HasColumnName("id");
        report.Property(item => item.PeriodId).HasColumnName("periodo_id");
        report.Property(item => item.TeacherKey).HasColumnName("docente_clave");
        report.Property(item => item.SubjectKey).HasColumnName("clave_materia");
        report.Property(item => item.Group).HasColumnName("grupo");
        report.Property(item => item.ReportingMonth).HasColumnName("reporting_month");
        report.Property(item => item.TotalStudents).HasColumnName("total_students");
        report.Property(item => item.FailedStudents).HasColumnName("failed_students");
        report.Property(item => item.FailurePercentage).HasColumnName("failure_percentage").HasPrecision(5, 2);
        report.Property(item => item.FailedUnits).HasColumnName("failed_units");
        report.Property(item => item.RiskLevel).HasColumnName("risk_level");
        report.Property(item => item.PreventiveActions).HasColumnName("preventive_actions");
        report.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        report.Property(item => item.CreatedBy).HasColumnName("created_by");
        report.Property(item => item.CreatedIp).HasColumnName("created_ip");
        report.Property(item => item.IsDeleted).HasColumnName("is_deleted");

        var tracking = modelBuilder.Entity<TutoringUnitFailureTracking>();
        tracking.ToTable("tutoring_unit_failure_tracking");
        tracking.Property(item => item.Id).HasColumnName("id");
        tracking.Property(item => item.PeriodId).HasColumnName("periodo_id");
        tracking.Property(item => item.TeacherKey).HasColumnName("docente_clave");
        tracking.Property(item => item.RowsPayload).HasColumnName("rows_payload").HasColumnType("jsonb");
        tracking.Property(item => item.Comments).HasColumnName("comments");
        tracking.Property(item => item.Version).HasColumnName("version");
        tracking.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        tracking.Property(item => item.CreatedBy).HasColumnName("created_by");
        tracking.Property(item => item.CreatedIp).HasColumnName("created_ip");
        tracking.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        tracking.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        tracking.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        tracking.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        tracking.Property(item => item.RowVersion).IsRowVersion();

        var semester = modelBuilder.Entity<TutoringSemesterReport>();
        semester.ToTable("tutoring_semester_reports");
        semester.HasKey(item => item.PeriodId);
        semester.Property(item => item.PeriodId).HasColumnName("periodo_id").ValueGeneratedNever();
        semester.Property(item => item.TabsPayload).HasColumnName("tabs_payload").HasColumnType("jsonb");
        semester.Property(item => item.ClosurePayload).HasColumnName("closure_payload").HasColumnType("jsonb");
        semester.Property(item => item.FinalizedAt).HasColumnName("finalized_at");
        semester.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        semester.Property(item => item.CreatedBy).HasColumnName("created_by");
        semester.Property(item => item.CreatedIp).HasColumnName("created_ip");
        semester.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        semester.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        semester.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        semester.Property(item => item.RowVersion).IsRowVersion();

        var matrix = modelBuilder.Entity<TutoringCoordinatorMatrixTab>();
        matrix.ToTable("tutoring_coordinator_matrix_tabs");
        matrix.HasKey(item => new { item.PeriodId, item.TabKey }).HasName("pk_tutoring_coordinator_matrix_tabs");
        matrix.Property(item => item.PeriodId).HasColumnName("periodo_id");
        matrix.Property(item => item.TabKey).HasColumnName("tab_key");
        matrix.Property(item => item.Payload).HasColumnName("tab_payload").HasColumnType("jsonb");
        matrix.Property(item => item.IsCompleted).HasColumnName("is_completed");
        matrix.Property(item => item.Version).HasColumnName("version").IsConcurrencyToken();
        matrix.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        matrix.Property(item => item.CreatedBy).HasColumnName("created_by");
        matrix.Property(item => item.CreatedIp).HasColumnName("created_ip");
        matrix.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        matrix.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        matrix.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        matrix.Property(item => item.IsDeleted).HasColumnName("is_deleted");

        var assignment = modelBuilder.Entity<TutoringGroupAssignment>();
        assignment.ToTable("tutoring_group_assignments");
        assignment.Property(item => item.Id).HasColumnName("id");
        assignment.Property(item => item.PeriodId).HasColumnName("periodo_id");
        assignment.Property(item => item.TeacherKey).HasColumnName("docente_clave");
        assignment.Property(item => item.CareerId).HasColumnName("carrera_id");
        assignment.Property(item => item.CareerName).HasColumnName("career_name");
        assignment.Property(item => item.Semester).HasColumnName("semestre");
        assignment.Property(item => item.Group).HasColumnName("grupo");
        assignment.Property(item => item.Shift).HasColumnName("turno");
        assignment.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        assignment.Property(item => item.CreatedBy).HasColumnName("created_by");
        assignment.Property(item => item.CreatedIp).HasColumnName("created_ip");
        assignment.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        assignment.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        assignment.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        assignment.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        assignment.Property(item => item.DeletedAt).HasColumnName("deleted_at");
        assignment.Property(item => item.DeletedBy).HasColumnName("deleted_by");
        assignment.Property(item => item.DeletedIp).HasColumnName("deleted_ip");
        assignment.Property(item => item.Version).IsRowVersion();

        var groupStudent = modelBuilder.Entity<TutoringGroupStudent>();
        groupStudent.ToTable("tutoring_group_students");
        groupStudent.HasKey(item => item.Id);
        groupStudent.Property(item => item.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        groupStudent.Property(item => item.AssignmentId).HasColumnName("assignment_id");
        groupStudent.Property(item => item.ListNumber).HasColumnName("list_number");
        groupStudent.Property(item => item.Matricula).HasColumnName("matricula").HasMaxLength(32).IsRequired();
        groupStudent.Property(item => item.FullName).HasColumnName("full_name").HasMaxLength(160).IsRequired();
        groupStudent.Property(item => item.FirstNames).HasColumnName("first_names").HasMaxLength(120).IsRequired();
        groupStudent.Property(item => item.PaternalLastName).HasColumnName("paternal_last_name").HasMaxLength(80).IsRequired();
        groupStudent.Property(item => item.MaternalLastName).HasColumnName("maternal_last_name").HasMaxLength(80).IsRequired();
        groupStudent.Property(item => item.IsRepeatingSemester).HasColumnName("is_repeating_semester");
        groupStudent.Property(item => item.Sex).HasColumnName("sex").HasMaxLength(1);
        groupStudent.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        groupStudent.Property(item => item.CreatedBy).HasColumnName("created_by");
        groupStudent.Property(item => item.CreatedIp).HasColumnName("created_ip");
        groupStudent.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        groupStudent.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        groupStudent.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        groupStudent.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        groupStudent.Property(item => item.DeletedAt).HasColumnName("deleted_at");
        groupStudent.Property(item => item.DeletedBy).HasColumnName("deleted_by");
        groupStudent.Property(item => item.DeletedIp).HasColumnName("deleted_ip");

        var groupSubject = modelBuilder.Entity<TutoringGroupSubject>();
        groupSubject.ToTable("tutoring_group_subjects");
        groupSubject.HasKey(item => item.Id);
        groupSubject.Property(item => item.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        groupSubject.Property(item => item.AssignmentId).HasColumnName("assignment_id");
        groupSubject.Property(item => item.SubjectOrder).HasColumnName("subject_order");
        groupSubject.Property(item => item.SubjectCode).HasColumnName("subject_code").HasMaxLength(32).IsRequired();
        groupSubject.Property(item => item.SubjectName).HasColumnName("subject_name").HasMaxLength(160).IsRequired();
        groupSubject.Property(item => item.TeacherName).HasColumnName("teacher_name").HasMaxLength(160).IsRequired();
        groupSubject.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        groupSubject.Property(item => item.CreatedBy).HasColumnName("created_by");
        groupSubject.Property(item => item.CreatedIp).HasColumnName("created_ip");
        groupSubject.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        groupSubject.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        groupSubject.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        groupSubject.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        groupSubject.Property(item => item.DeletedAt).HasColumnName("deleted_at");
        groupSubject.Property(item => item.DeletedBy).HasColumnName("deleted_by");
        groupSubject.Property(item => item.DeletedIp).HasColumnName("deleted_ip");

        var rejection = modelBuilder.Entity<TutoringPendingUserRejection>();
        rejection.ToTable("tutoring_pending_user_rejections");
        rejection.HasKey(item => item.Id);
        rejection.Property(item => item.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        rejection.Property(item => item.UserId).HasColumnName("user_id");
        rejection.Property(item => item.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
        rejection.Property(item => item.FullName).HasColumnName("full_name").HasMaxLength(160).IsRequired();
        rejection.Property(item => item.Reason).HasColumnName("reason").HasMaxLength(300).IsRequired();
        rejection.Property(item => item.RejectedAt).HasColumnName("rejected_at");
        rejection.Property(item => item.RejectedBy).HasColumnName("rejected_by").HasMaxLength(254).IsRequired();
        rejection.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        rejection.Property(item => item.CreatedBy).HasColumnName("created_by");
        rejection.Property(item => item.CreatedIp).HasColumnName("created_ip");
        rejection.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        rejection.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        rejection.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        rejection.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        rejection.Property(item => item.DeletedAt).HasColumnName("deleted_at");
        rejection.Property(item => item.DeletedBy).HasColumnName("deleted_by");
        rejection.Property(item => item.DeletedIp).HasColumnName("deleted_ip");

        var user = modelBuilder.Entity<User>();

        user.ToTable("users", table =>
            table.HasCheckConstraint("ck_users_role", "role IN ('Admin', 'User', 'Reviewer', 'Pending')"));
        user.HasKey(item => item.Id).HasName("pk_users");
        user.HasIndex(item => item.Username).IsUnique().HasDatabaseName("uq_users_username");
        user.HasIndex(item => item.Email).IsUnique().HasDatabaseName("uq_users_email");

        user.Property(item => item.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        user.Property(item => item.ExternalId).HasColumnName("external_id");
        user.HasIndex(item => item.ExternalId).IsUnique().HasDatabaseName("uq_users_external_id");
        user.Property(item => item.Username).HasColumnName("username").HasMaxLength(254).IsRequired();
        user.Property(item => item.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
        user.Property(item => item.Password).HasColumnName("password").HasMaxLength(512);
        user.Property(item => item.Name).HasColumnName("name").HasMaxLength(160).IsRequired();
        user.Property(item => item.Role).HasColumnName("role").HasMaxLength(16).IsRequired();
        user.Property(item => item.DocenteClave).HasColumnName("docente_clave").HasMaxLength(5);
        user.HasIndex(item => item.DocenteClave).IsUnique().HasDatabaseName("uq_users_docente_clave");
        user.Property(item => item.IsActive).HasColumnName("is_active").IsRequired();
        user.Property(item => item.CreatedAt)
            .HasColumnName("created_at")
            .HasDefaultValueSql("CURRENT_TIMESTAMP")
            .IsRequired();
        user.Property(item => item.SignatureImage).HasColumnName("signature_image");
        user.Property(item => item.SignatureContentType).HasColumnName("signature_content_type").HasMaxLength(32);
        user.Property(item => item.SignatureUpdatedAt).HasColumnName("signature_updated_at");

        var period = modelBuilder.Entity<AcademicPeriod>();
        period.ToTable("tutoring_academic_periods");
        period.HasKey(item => item.Id);
        period.Property(item => item.Id).HasColumnName("periodo_id").ValueGeneratedNever();
        period.Property(item => item.Label).HasColumnName("periodo").HasMaxLength(40).IsRequired();
        period.Property(item => item.ShortName).HasColumnName("nombre_corto").HasMaxLength(20).IsRequired();
        period.Property(item => item.IsActive).HasColumnName("is_active");
        period.Property(item => item.IsDeleted).HasColumnName("is_deleted");

        var career = modelBuilder.Entity<AcademicCareer>();
        career.ToTable("tutoring_careers");
        career.HasKey(item => item.Id);
        career.Property(item => item.Id).HasColumnName("carrera_id").ValueGeneratedNever();
        career.Property(item => item.Name).HasColumnName("carrera").HasMaxLength(90).IsRequired();
        career.Property(item => item.ShortName).HasColumnName("nombre_corto").HasMaxLength(50);
        career.Property(item => item.IsActive).HasColumnName("vigente");
        career.Property(item => item.IsDeleted).HasColumnName("is_deleted");

        var subject = modelBuilder.Entity<AcademicSubject>();
        subject.ToTable("tutoring_subjects");
        subject.HasKey(item => item.Key);
        subject.Property(item => item.Key).HasColumnName("clave_materia").HasMaxLength(32);
        subject.Property(item => item.OfficialCode).HasColumnName("clave_oficial").HasMaxLength(32).IsRequired();
        subject.Property(item => item.Name).HasColumnName("asignatura").HasMaxLength(120).IsRequired();
        subject.Property(item => item.IsDeleted).HasColumnName("is_deleted");

        var student = modelBuilder.Entity<TutoringStudent>();
        student.ToTable("tutoring_students");
        student.HasKey(item => item.Matricula);
        student.Property(item => item.Matricula).HasColumnName("matricula").HasMaxLength(32);
        student.Property(item => item.FirstName).HasColumnName("nombre").HasMaxLength(120).IsRequired();
        student.Property(item => item.LastNames).HasColumnName("apellidos").HasMaxLength(120).IsRequired();
        student.Property(item => item.Sex).HasColumnName("sexo").HasMaxLength(1);
        student.Property(item => item.Email).HasColumnName("correo").HasMaxLength(254);
        student.Property(item => item.CareerId).HasColumnName("carrera_id");
        student.Property(item => item.Semester).HasColumnName("semestre");
        student.Property(item => item.Status).HasColumnName("estatus").HasMaxLength(20).IsRequired();
        student.Property(item => item.CreatedAt).HasColumnName("created_at").ValueGeneratedOnAdd();
        student.Property(item => item.CreatedBy).HasColumnName("created_by");
        student.Property(item => item.CreatedIp).HasColumnName("created_ip");
        student.Property(item => item.UpdatedAt).HasColumnName("updated_at").ValueGeneratedOnAddOrUpdate();
        student.Property(item => item.UpdatedBy).HasColumnName("updated_by");
        student.Property(item => item.UpdatedIp).HasColumnName("updated_ip");
        student.Property(item => item.IsDeleted).HasColumnName("is_deleted");
        student.Property(item => item.DeletedAt).HasColumnName("deleted_at");
        student.Property(item => item.DeletedBy).HasColumnName("deleted_by");
        student.Property(item => item.DeletedIp).HasColumnName("deleted_ip");
        student.Ignore(item => item.FullName);
        student.HasOne<AcademicCareer>().WithMany().HasForeignKey(item => item.CareerId);

        var auditLog = modelBuilder.Entity<TutoringAuditLog>();
        auditLog.ToTable("tutoring_audit_log");
        auditLog.HasKey(item => item.Id);
        auditLog.Property(item => item.Id).HasColumnName("id").ValueGeneratedOnAdd();
        auditLog.Property(item => item.TableName).HasColumnName("table_name").HasMaxLength(128).IsRequired();
        auditLog.Property(item => item.RecordId).HasColumnName("record_id").HasMaxLength(128).IsRequired();
        auditLog.Property(item => item.Action).HasColumnName("action").HasMaxLength(10).IsRequired();
        auditLog.Property(item => item.Actor).HasColumnName("actor").HasMaxLength(254).IsRequired();
        auditLog.Property(item => item.ChangedAt).HasColumnName("changed_at");
        auditLog.Property(item => item.OldData).HasColumnName("old_data").HasColumnType("jsonb");
        auditLog.Property(item => item.NewData).HasColumnName("new_data").HasColumnType("jsonb");
        auditLog.Property(item => item.ChangedFields).HasColumnName("changed_fields").HasColumnType("text[]");
    }
}
