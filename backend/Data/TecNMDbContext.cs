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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var deliverable = modelBuilder.Entity<TutoringDeliverable>();
        deliverable.ToTable("tutoring_deliverables");
        deliverable.Property(item => item.CreatedBy).HasColumnName("created_by");
        deliverable.Property(item => item.CreatedIp).HasColumnName("created_ip");
        deliverable.Property(item => item.ReviewedAt).HasColumnName("reviewed_at");
        deliverable.Property(item => item.ReviewedBy).HasColumnName("reviewed_by");
        deliverable.Property(item => item.ReviewedIp).HasColumnName("reviewed_ip");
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

        var user = modelBuilder.Entity<User>();

        user.ToTable("users", table =>
            table.HasCheckConstraint("ck_users_role", "role IN ('Admin', 'User')"));
        user.HasKey(item => item.Id).HasName("pk_users");
        user.HasIndex(item => item.Username).IsUnique().HasDatabaseName("uq_users_username");
        user.HasIndex(item => item.Email).IsUnique().HasDatabaseName("uq_users_email");

        user.Property(item => item.Id).HasColumnName("id").HasDefaultValueSql("gen_random_uuid()");
        user.Property(item => item.Username).HasColumnName("username").HasMaxLength(64).IsRequired();
        user.Property(item => item.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
        user.Property(item => item.Password).HasColumnName("password").HasMaxLength(512).IsRequired();
        user.Property(item => item.Name).HasColumnName("name").HasMaxLength(160).IsRequired();
        user.Property(item => item.Role).HasColumnName("role").HasMaxLength(16).IsRequired();
        user.Property(item => item.DocenteClave).HasColumnName("docente_clave").HasMaxLength(5);
        user.HasIndex(item => item.DocenteClave).IsUnique().HasDatabaseName("uq_users_docente_clave");
        user.Property(item => item.IsActive).HasColumnName("is_active").IsRequired();
        user.Property(item => item.CreatedAt)
            .HasColumnName("created_at")
            .HasDefaultValueSql("CURRENT_TIMESTAMP")
            .IsRequired();
    }
}
