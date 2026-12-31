#pragma warning disable IDE0290

using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using GradeProgressMonitoring.Models;
using GradeProgressMonitoring.Services;

namespace GradeProgressMonitoring.Data
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }


        // ==================================================
        // INSTITUTIONAL STRUCTURE
        // ==================================================

        public DbSet<College> Colleges => Set<College>();

        public DbSet<Department> Departments => Set<Department>();

        public DbSet<AcademicProgram> AcademicPrograms =>
            Set<AcademicProgram>();

        public DbSet<CurriculumVersion> CurriculumVersions =>
            Set<CurriculumVersion>();

        public DbSet<TeacherProfile> TeacherProfiles =>
            Set<TeacherProfile>();

        public DbSet<DepartmentHeadAssignment> DepartmentHeadAssignments =>
            Set<DepartmentHeadAssignment>();

        public DbSet<CollegeSecretaryAssignment> CollegeSecretaryAssignments =>
            Set<CollegeSecretaryAssignment>();


        // ==================================================
        // ACADEMIC STRUCTURE
        // ==================================================

        public DbSet<ClassOffering> ClassOfferings =>
            Set<ClassOffering>();

        public DbSet<StudentProfile> StudentProfiles =>
            Set<StudentProfile>();

        public DbSet<Enrollment> Enrollments =>
            Set<Enrollment>();


        // ==================================================
        // SUBJECT CATALOG AND APPROVAL HISTORY
        // ==================================================

        public DbSet<SubjectCatalog> SubjectCatalogs =>
            Set<SubjectCatalog>();

        public DbSet<SubjectReviewHistory> SubjectReviewHistories =>
            Set<SubjectReviewHistory>();


        // ==================================================
        // GRADING CONFIGURATION
        // ==================================================

        public DbSet<GradingComponent> GradingComponents =>
            Set<GradingComponent>();

        public DbSet<ComponentItem> ComponentItems =>
            Set<ComponentItem>();

        public DbSet<LabRubricCriterion> LabRubricCriteria =>
            Set<LabRubricCriterion>();


        // ==================================================
        // GRADING CONFIGURATION REVISION HISTORY
        // ==================================================

        public DbSet<GradingConfigurationRevision>
            GradingConfigurationRevisions =>
                Set<GradingConfigurationRevision>();


        // ==================================================
        // SCORES AND SUBMISSIONS
        // ==================================================

        public DbSet<AssessmentScoreRecord> AssessmentScoreRecords => Set<AssessmentScoreRecord>();
        public DbSet<AssessmentScoreCorrection> AssessmentScoreCorrections => Set<AssessmentScoreCorrection>();

        public DbSet<ScoreEntry> ScoreEntries =>
            Set<ScoreEntry>();

        public DbSet<LabActivitySubmission> LabActivitySubmissions =>
            Set<LabActivitySubmission>();

        public DbSet<LabRubricScore> LabRubricScores =>
            Set<LabRubricScore>();


        // ==================================================
        // ATTENDANCE MANAGEMENT
        // ==================================================
        public DbSet<AttendancePolicy> AttendancePolicies => Set<AttendancePolicy>();

        public DbSet<ClassAttendancePolicy> ClassAttendancePolicies =>
            Set<ClassAttendancePolicy>();

        public DbSet<ClassAttendancePolicyChange> ClassAttendancePolicyChanges =>
            Set<ClassAttendancePolicyChange>();

        public DbSet<AttendanceMeeting> AttendanceMeetings => Set<AttendanceMeeting>();
        public DbSet<FacultyMeetingReport> FacultyMeetingReports => Set<FacultyMeetingReport>();
        public DbSet<FacultyPerformancePlan> FacultyPerformancePlans => Set<FacultyPerformancePlan>();
        public DbSet<FacultyPerformanceReview> FacultyPerformanceReviews => Set<FacultyPerformanceReview>();
        public DbSet<FacultyDevelopmentPlan> FacultyDevelopmentPlans => Set<FacultyDevelopmentPlan>();
        public DbSet<FacultyTrainingProvider> FacultyTrainingProviders => Set<FacultyTrainingProvider>();
        public DbSet<FacultyTrainingOpportunity> FacultyTrainingOpportunities => Set<FacultyTrainingOpportunity>();

        public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();

        public DbSet<AttendanceCorrectionHistory> AttendanceCorrectionHistories =>
            Set<AttendanceCorrectionHistory>();


        // Participation history is independent of numeric scores.
        public DbSet<ParticipationOpportunityEvent> ParticipationOpportunityEvents =>
            Set<ParticipationOpportunityEvent>();

        public DbSet<StudentResidencySnapshot> StudentResidencySnapshots => Set<StudentResidencySnapshot>();
        public DbSet<StudentAcademicTermSnapshot> StudentAcademicTermSnapshots => Set<StudentAcademicTermSnapshot>();
        public DbSet<StudentAcademicConsultation> StudentAcademicConsultations => Set<StudentAcademicConsultation>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // Teacher-entered IFAR reporting position; not an authorization role.
            builder.Entity<TeacherProfile>().Property<string>("FacultyPosition")
                .HasMaxLength(150).IsRequired(false);

            // Faculty IPCR targets are editable drafts, independent of grade rules.
            var performancePlan = builder.Entity<FacultyPerformancePlan>();
            performancePlan.HasOne<TeacherProfile>().WithMany()
                .HasForeignKey(p => p.TeacherProfileId).OnDelete(DeleteBehavior.Restrict);
            performancePlan.HasIndex(p => new { p.TeacherProfileId, p.ReportingYear, p.Half }).IsUnique();
            performancePlan.Property(p => p.Revision).IsConcurrencyToken();
            performancePlan.ToTable(t => {
                t.HasCheckConstraint("CK_FacultyPerformancePlans_Year", "\"ReportingYear\" BETWEEN 2000 AND 2099");
                t.HasCheckConstraint("CK_FacultyPerformancePlans_Half", "\"Half\" IN (1, 2)");
                t.HasCheckConstraint("CK_FacultyPerformancePlans_Revision", "\"Revision\" > 0");
            });

            var performanceReview = builder.Entity<FacultyPerformanceReview>();
            performanceReview.HasOne<TeacherProfile>().WithMany()
                .HasForeignKey(p => p.TeacherProfileId).OnDelete(DeleteBehavior.Restrict);
            performanceReview.HasIndex(p => new { p.TeacherProfileId, p.ReportingYear, p.Half }).IsUnique();
            performanceReview.Property(p => p.Revision).IsConcurrencyToken();
            performanceReview.ToTable(t => {
                t.HasCheckConstraint("CK_FacultyPerformanceReviews_Year", "\"ReportingYear\" BETWEEN 2000 AND 2099");
                t.HasCheckConstraint("CK_FacultyPerformanceReviews_Half", "\"Half\" IN (1, 2)");
                t.HasCheckConstraint("CK_FacultyPerformanceReviews_Revision", "\"Revision\" > 0");
            });

            var development = builder.Entity<FacultyDevelopmentPlan>();
            development.HasOne<TeacherProfile>().WithMany().HasForeignKey(p => p.TeacherProfileId).OnDelete(DeleteBehavior.Restrict);
            development.HasIndex(p => new { p.TeacherProfileId, p.PeriodStart }).IsUnique();
            development.Property(p => p.Revision).IsConcurrencyToken();
            development.ToTable(t => t.HasCheckConstraint("CK_FacultyDevelopmentPlans_Revision", "\"Revision\" > 0"));
            var trainingProvider = builder.Entity<FacultyTrainingProvider>();
            trainingProvider.HasOne<TeacherProfile>().WithMany().HasForeignKey(p => p.SuggestedByTeacherProfileId).OnDelete(DeleteBehavior.Restrict);
            trainingProvider.Property(p => p.Revision).IsConcurrencyToken();
            trainingProvider.ToTable(t => t.HasCheckConstraint("CK_FacultyTrainingProviders_Revision", "\"Revision\" > 0"));
            var opportunity = builder.Entity<FacultyTrainingOpportunity>();
            opportunity.HasOne<FacultyTrainingProvider>().WithMany().HasForeignKey(p => p.ProviderId).OnDelete(DeleteBehavior.Restrict);
            opportunity.Property(p => p.Revision).IsConcurrencyToken();
            opportunity.ToTable(t => t.HasCheckConstraint("CK_FacultyTrainingOpportunities_Revision", "\"Revision\" > 0"));

            ConfigureAttendance(builder);
            ConfigureFacultyMeetingReports(builder);
            ConfigureParticipation(builder);
            ConfigureResidencySnapshots(builder);
            ConfigureAcademicRetention(builder);
            ConfigureAssessmentScoreRecords(builder);
            ConfigureAssessmentScoreCorrections(builder);


            // ==================================================
            // COLLEGE CONFIGURATION
            // ==================================================

            builder.Entity<College>()
                .HasIndex(c => c.Code)
                .IsUnique();


            // ==================================================
            // DEPARTMENT CONFIGURATION
            // ==================================================

            builder.Entity<Department>()
                .HasIndex(d => new
                {
                    d.CollegeId,
                    d.Code
                })
                .IsUnique();

            builder.Entity<Department>()
                .HasOne(d => d.College)
                .WithMany(c => c.Departments)
                .HasForeignKey(d => d.CollegeId)
                .OnDelete(DeleteBehavior.Restrict);


            // ==================================================
            // DEPARTMENT HEAD ASSIGNMENTS
            // ==================================================

            var headAssignment = builder.Entity<DepartmentHeadAssignment>();

            headAssignment
                .HasOne(a => a.Department)
                .WithMany()
                .HasForeignKey(a => a.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);

            headAssignment
                .HasOne(a => a.User)
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            headAssignment
                .HasOne(a => a.AssignedByUser)
                .WithMany()
                .HasForeignKey(a => a.AssignedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            headAssignment
                .HasOne(a => a.EndedByUser)
                .WithMany()
                .HasForeignKey(a => a.EndedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            // At most one current designation per department.
            headAssignment
                .HasIndex(a => a.DepartmentId)
                .HasDatabaseName("UX_DepartmentHeadAssignments_ActiveDepartment")
                .IsUnique()
                .HasFilter("\"EndedAtUtc\" IS NULL");

            // Historical assignments and scope checks.
            headAssignment
                .HasIndex(a => new { a.DepartmentId, a.AssignedAtUtc })
                .HasDatabaseName("IX_DepartmentHeadAssignments_Department_AssignedAt");

            headAssignment
                .HasIndex(a => new { a.UserId, a.EndedAtUtc })
                .HasDatabaseName("IX_DepartmentHeadAssignments_User_EndedAt");

            headAssignment
                .HasIndex(a => a.AssignedByUserId)
                .HasDatabaseName("IX_DepartmentHeadAssignments_AssignedByUserId");

            headAssignment
                .HasIndex(a => a.EndedByUserId)
                .HasDatabaseName("IX_DepartmentHeadAssignments_EndedByUserId");

            // Prevent concurrent termination of the same appointment.
            headAssignment
                .Property(a => a.EndedAtUtc)
                .IsConcurrencyToken();


            // ==================================================
            // COLLEGE SECRETARY ASSIGNMENTS
            // ==================================================

            var secretaryAssignment = builder.Entity<CollegeSecretaryAssignment>();

            secretaryAssignment
                .HasOne(a => a.College)
                .WithMany()
                .HasForeignKey(a => a.CollegeId)
                .OnDelete(DeleteBehavior.Restrict);

            secretaryAssignment
                .HasOne(a => a.User)
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            secretaryAssignment
                .HasOne(a => a.AssignedByUser)
                .WithMany()
                .HasForeignKey(a => a.AssignedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            secretaryAssignment
                .HasOne(a => a.EndedByUser)
                .WithMany()
                .HasForeignKey(a => a.EndedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            // At most one current designation per college.
            secretaryAssignment
                .HasIndex(a => a.CollegeId)
                .HasDatabaseName("UX_CollegeSecretaryAssignments_ActiveCollege")
                .IsUnique()
                .HasFilter("\"EndedAtUtc\" IS NULL");

            // A secretary account may represent only one college at a time.
            secretaryAssignment
                .HasIndex(a => a.UserId)
                .HasDatabaseName("UX_CollegeSecretaryAssignments_ActiveUser")
                .IsUnique()
                .HasFilter("\"EndedAtUtc\" IS NULL");

            // Historical assignments and scope checks.
            secretaryAssignment
                .HasIndex(a => new { a.CollegeId, a.AssignedAtUtc })
                .HasDatabaseName("IX_CollegeSecretaryAssignments_College_AssignedAt");

            secretaryAssignment
                .HasIndex(a => new { a.UserId, a.EndedAtUtc })
                .HasDatabaseName("IX_CollegeSecretaryAssignments_User_EndedAt");

            secretaryAssignment
                .HasIndex(a => a.AssignedByUserId)
                .HasDatabaseName("IX_CollegeSecretaryAssignments_AssignedByUserId");

            secretaryAssignment
                .HasIndex(a => a.EndedByUserId)
                .HasDatabaseName("IX_CollegeSecretaryAssignments_EndedByUserId");

            // Prevent concurrent termination of the same appointment.
            secretaryAssignment
                .Property(a => a.EndedAtUtc)
                .IsConcurrencyToken();


            // ==================================================
            // ACADEMIC PROGRAM CONFIGURATION
            // ==================================================

            builder.Entity<AcademicProgram>()
                .HasOne(p => p.Department)
                .WithMany()
                .HasForeignKey(p => p.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<AcademicProgram>()
                .HasIndex(p => new
                {
                    p.DepartmentId,
                    p.Code
                })
                .HasDatabaseName("UX_AcademicPrograms_Department_Code")
                .IsUnique();


            // ==================================================
            // CURRICULUM VERSION CONFIGURATION
            // ==================================================

            builder.Entity<CurriculumVersion>()
                .HasOne(c => c.AcademicProgram)
                .WithMany(p => p.CurriculumVersions)
                .HasForeignKey(c => c.AcademicProgramId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<CurriculumVersion>()
                .HasIndex(c => new
                {
                    c.AcademicProgramId,
                    c.Code
                })
                .HasDatabaseName("UX_CurriculumVersions_Program_Code")
                .IsUnique();


            // ==================================================
            // TEACHER CONFIGURATION
            // ==================================================

            builder.Entity<TeacherProfile>()
                .HasIndex(t => t.UserId)
                .IsUnique();

            builder.Entity<TeacherProfile>()
                .HasOne(t => t.User)
                .WithOne(u => u.TeacherProfile)
                .HasForeignKey<TeacherProfile>(t => t.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<TeacherProfile>()
                .HasOne(t => t.Department)
                .WithMany()
                .HasForeignKey(t => t.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);


            // ==================================================
            // SUBJECT CATALOG CONFIGURATION
            // ==================================================

            builder.Entity<SubjectCatalog>()
                .HasOne(s => s.CurriculumVersion)
                .WithMany()
                .HasForeignKey(s => s.CurriculumVersionId)
                .OnDelete(DeleteBehavior.Restrict);


            // Legacy department relationship.

            builder.Entity<SubjectCatalog>()
                .HasOne(s => s.Department)
                .WithMany()
                .HasForeignKey(s => s.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);


            // Link to previous subject version.

            builder.Entity<SubjectCatalog>()
                .HasOne(s => s.PreviousSubjectVersion)
                .WithMany()
                .HasForeignKey(s => s.PreviousSubjectVersionId)
                .OnDelete(DeleteBehavior.Restrict);


            // Teacher who submitted the subject.

            builder.Entity<SubjectCatalog>()
                .HasOne(s => s.SubmittedByUser)
                .WithMany()
                .HasForeignKey(s => s.SubmittedByUserId)
                .OnDelete(DeleteBehavior.Restrict);


            // Administrator who reviewed the subject.

            builder.Entity<SubjectCatalog>()
                .HasOne(s => s.ReviewedByUser)
                .WithMany()
                .HasForeignKey(s => s.ReviewedByUserId)
                .OnDelete(DeleteBehavior.Restrict);


            // Prevent duplicate subject codes within
            // the same official curriculum version.

            builder.Entity<SubjectCatalog>()
                .HasIndex(s => new
                {
                    s.CurriculumVersionId,
                    s.NormalizedSubjectCode
                })
                .HasDatabaseName("UX_SubjectCatalog_Curriculum_Code")
                .IsUnique()
                .HasFilter("\"CurriculumVersionId\" IS NOT NULL");


            // ==================================================
            // SUBJECT REVIEW HISTORY
            // ==================================================

            builder.Entity<SubjectReviewHistory>()
                .HasOne(h => h.SubjectCatalog)
                .WithMany()
                .HasForeignKey(h => h.SubjectCatalogId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<SubjectReviewHistory>()
                .HasOne(h => h.ActorUser)
                .WithMany()
                .HasForeignKey(h => h.ActorUserId)
                .OnDelete(DeleteBehavior.Restrict);


            // ==================================================
            // CLASS OFFERING RELATIONSHIPS
            // ==================================================

            builder.Entity<ClassOffering>()
                .HasOne(c => c.TeacherProfile)
                .WithMany()
                .HasForeignKey(c => c.TeacherProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<ClassOffering>()
                .HasOne(c => c.SubjectCatalog)
                .WithMany()
                .HasForeignKey(c => c.SubjectCatalogId)
                .OnDelete(DeleteBehavior.Restrict);


            // ==================================================
            // TEACHER-OWNED, CATALOG-LINKED CLASS OFFERINGS
            // ==================================================

            builder.Entity<ClassOffering>()
                .HasIndex(c => new
                {
                    c.TeacherProfileId,
                    c.SubjectCatalogId,
                    c.Term,
                    c.SchoolYear,
                    c.CourseYearSection,
                    c.ClassType
                })
                .HasDatabaseName("UX_ClassOfferings_Teacher_Catalog")
                .IsUnique()
                .HasFilter(
                    "\"TeacherProfileId\" IS NOT NULL AND " +
                    "\"SubjectCatalogId\" IS NOT NULL");


            // ==================================================
            // TEACHER-OWNED LEGACY CLASS OFFERINGS
            // ==================================================

            builder.Entity<ClassOffering>()
                .HasIndex(c => new
                {
                    c.TeacherProfileId,
                    c.SubjectCode,
                    c.Term,
                    c.SchoolYear,
                    c.CourseYearSection,
                    c.ClassType
                })
                .HasDatabaseName("UX_ClassOfferings_Teacher_Legacy")
                .IsUnique()
                .HasFilter(
                    "\"TeacherProfileId\" IS NOT NULL AND " +
                    "\"SubjectCatalogId\" IS NULL");


            // ==================================================
            // UNASSIGNED, CATALOG-LINKED CLASS OFFERINGS
            // ==================================================

            builder.Entity<ClassOffering>()
                .HasIndex(c => new
                {
                    c.SubjectCatalogId,
                    c.Term,
                    c.SchoolYear,
                    c.CourseYearSection,
                    c.ClassType
                })
                .HasDatabaseName("UX_ClassOfferings_Unassigned_Catalog")
                .IsUnique()
                .HasFilter(
                    "\"TeacherProfileId\" IS NULL AND " +
                    "\"SubjectCatalogId\" IS NOT NULL");


            // ==================================================
            // UNASSIGNED LEGACY CLASS OFFERINGS
            // ==================================================

            builder.Entity<ClassOffering>()
                .HasIndex(c => new
                {
                    c.SubjectCode,
                    c.Term,
                    c.SchoolYear,
                    c.CourseYearSection,
                    c.ClassType
                })
                .HasDatabaseName("UX_ClassOfferings_Unassigned_Legacy")
                .IsUnique()
                .HasFilter(
                    "\"TeacherProfileId\" IS NULL AND " +
                    "\"SubjectCatalogId\" IS NULL");


            // ==================================================
            // ENROLLMENT CONFIGURATION
            // ==================================================

            builder.Entity<Enrollment>()
                .HasIndex(e => new
                {
                    e.ClassOfferingId,
                    e.StudentNo
                })
                .IsUnique();

            builder.Entity<Enrollment>()
                .HasOne(e => e.StudentProfile)
                .WithMany(sp => sp.Enrollments)
                .HasForeignKey(e => e.StudentProfileId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Enrollment>()
                .HasOne(e => e.StudentUser)
                .WithMany()
                .HasForeignKey(e => e.StudentUserId)
                .OnDelete(DeleteBehavior.Restrict);


            // ==================================================
            // APPLICATION USER CONFIGURATION
            // ==================================================

            builder.Entity<ApplicationUser>()
                .HasOne(u => u.StudentProfile)
                .WithMany()
                .HasForeignKey(u => u.StudentProfileId)
                .OnDelete(DeleteBehavior.Restrict);


            // ==================================================
            // GRADING CONFIGURATION REVISION RELATIONSHIPS
            // ==================================================

            var revision =
                builder.Entity<GradingConfigurationRevision>();


            // Class offering relationship.

            revision
                .HasOne(r => r.ClassOffering)
                .WithMany()
                .HasForeignKey(r => r.ClassOfferingId)
                .OnDelete(DeleteBehavior.Restrict);


            // Department relationship.

            revision
                .HasOne(r => r.Department)
                .WithMany()
                .HasForeignKey(r => r.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);


            // Previous revision relationship.

            revision
                .HasOne(r => r.PreviousRevision)
                .WithMany()
                .HasForeignKey(r => r.PreviousRevisionId)
                .OnDelete(DeleteBehavior.Restrict);


            // User who created the revision.

            revision
                .HasOne(r => r.CreatedByUser)
                .WithMany()
                .HasForeignKey(r => r.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);


            // User who submitted the revision.

            revision
                .HasOne(r => r.SubmittedByUser)
                .WithMany()
                .HasForeignKey(r => r.SubmittedByUserId)
                .OnDelete(DeleteBehavior.Restrict);


            // User who reviewed the revision.

            revision
                .HasOne(r => r.ReviewedByUser)
                .WithMany()
                .HasForeignKey(r => r.ReviewedByUserId)
                .OnDelete(DeleteBehavior.Restrict);


            // User who presented the configuration.

            revision
                .HasOne(r => r.PresentedByUser)
                .WithMany()
                .HasForeignKey(r => r.PresentedByUserId)
                .OnDelete(DeleteBehavior.Restrict);


            // ==================================================
            // GRADING REVISION INDEXES
            // ==================================================

            // Prevent duplicate revision numbers
            // for the same class offering.

            revision
                .HasIndex(r => new
                {
                    r.ClassOfferingId,
                    r.RevisionNumber
                })
                .HasDatabaseName(
                    "UX_GradingConfigurationRevisions_Class_Revision")
                .IsUnique();


            // Department-level monitoring.

            revision
                .HasIndex(r => new
                {
                    r.DepartmentId,
                    r.Status
                })
                .HasDatabaseName(
                    "IX_GradingConfigurationRevisions_Department_Status");


            // Allow only one locked configuration per class.
            // Locked status = 5.

            revision
                .HasIndex(r => new
                {
                    r.ClassOfferingId,
                    r.Status
                })
                .HasDatabaseName(
                    "UX_GradingConfigurationRevisions_Locked")
                .IsUnique()
                .HasFilter("\"Status\" = 5");


            // Allow one ongoing configuration workflow per class.
            // Draft = 0, PendingApproval = 1, Approved = 4.

            revision
                .HasIndex(r => r.ClassOfferingId)
                .HasDatabaseName(
                    "UX_GradingConfigurationRevisions_InProgress")
                .IsUnique()
                .HasFilter("\"Status\" IN (0, 1, 4)");


            // Detect conflicting updates to revision status.

            revision
                .Property(r => r.Status)
                .IsConcurrencyToken();

            revision
                .Property(r => r.UpdatedAtUtc)
                .IsConcurrencyToken();


            // ==================================================
            // SCORE CONFIGURATION
            // ==================================================

            builder.Entity<ScoreEntry>()
                .HasIndex(s => new
                {
                    s.ComponentItemId,
                    s.StudentUserId
                })
                .IsUnique();

            builder.Entity<LabActivitySubmission>()
                .HasIndex(x => new
                {
                    x.ComponentItemId,
                    x.StudentUserId
                })
                .IsUnique();


            // ==================================================
            // DECIMAL PRECISION
            // ==================================================

            builder.Entity<ClassOffering>()
                .Property(c => c.Units)
                .HasPrecision(5, 2);

            builder.Entity<GradingComponent>()
                .Property(g => g.WeightPercent)
                .HasPrecision(5, 2);

            builder.Entity<LabRubricCriterion>()
                .Property(r => r.WeightPercent)
                .HasPrecision(5, 2);
        }


        // ==================================================
        // ATTENDANCE RELATIONSHIPS AND CONSTRAINTS
        // ==================================================
        private static void ConfigureAssessmentScoreRecords(ModelBuilder builder)
        {
            var record = builder.Entity<AssessmentScoreRecord>();
            record.ToTable("AssessmentScoreRecords");
            record.HasIndex(r => new { r.ComponentItemId, r.EnrollmentId })
                .IsUnique();
            record.HasIndex(r => new { r.ClassOfferingId, r.EnrollmentId });
            record.HasOne<Enrollment>().WithMany()
                .HasForeignKey(r => new { r.EnrollmentId, r.ClassOfferingId })
                .HasPrincipalKey(e => new { e.EnrollmentId, e.ClassOfferingId })
                .OnDelete(DeleteBehavior.Restrict);
            record.HasOne<ComponentItem>().WithMany()
                .HasForeignKey(r => r.ComponentItemId).OnDelete(DeleteBehavior.Restrict);
            record.HasOne<GradingConfigurationRevision>().WithMany()
                .HasForeignKey(r => r.GradingConfigurationRevisionId).OnDelete(DeleteBehavior.Restrict);
            record.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(r => r.EncodedByUserId).OnDelete(DeleteBehavior.Restrict);
            record.Property(r => r.MaximumScore).HasPrecision(12, 2);
            record.Property(r => r.DirectScore).HasPrecision(12, 2);
            record.Property(r => r.EarnedPoints).HasPrecision(12, 2);
            record.Property(r => r.DeductionPoints).HasPrecision(12, 2);
            record.Property(r => r.FinalRawScore).HasPrecision(12, 2);
            record.Property(r => r.EncodedByUserId).HasMaxLength(450).IsRequired();
        }

        private static void ConfigureAssessmentScoreCorrections(ModelBuilder builder)
        {
            var correction = builder.Entity<AssessmentScoreCorrection>();
            correction.ToTable("AssessmentScoreCorrections");
            correction.HasIndex(c => new { c.AssessmentScoreRecordId, c.CorrectionNumber })
                .IsUnique();
            correction.HasOne<AssessmentScoreRecord>().WithMany()
                .HasForeignKey(c => c.AssessmentScoreRecordId)
                .OnDelete(DeleteBehavior.Restrict);
            correction.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(c => c.CorrectedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            correction.Property(c => c.DirectScore).HasPrecision(12, 2);
            correction.Property(c => c.EarnedPoints).HasPrecision(12, 2);
            correction.Property(c => c.DeductionPoints).HasPrecision(12, 2);
            correction.Property(c => c.FinalRawScore).HasPrecision(12, 2);
            correction.Property(c => c.CorrectedByUserId).HasMaxLength(450).IsRequired();
        }

        private static void ConfigureAcademicRetention(ModelBuilder builder)
        {
            var term = builder.Entity<StudentAcademicTermSnapshot>();
            term.HasIndex(r => new { r.StudentUserId, r.StudentNumber, r.SchoolYearStart, r.Term, r.Revision }).IsUnique();
            term.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.StudentUserId).OnDelete(DeleteBehavior.Restrict);
            term.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
            term.ToTable(t =>
            {
                t.HasCheckConstraint("CK_AcademicTerm_Units", "\"EnrolledUnits100\" BETWEEN 1 AND 10000 AND ((\"FailedUnits100\" IS NULL AND \"FailedSubjects\" IS NULL) OR (\"FailedUnits100\" IS NOT NULL AND \"FailedSubjects\" IS NOT NULL AND \"FailedUnits100\" BETWEEN 0 AND \"EnrolledUnits100\" AND \"FailedSubjects\" BETWEEN 0 AND 100 AND (\"FailedUnits100\" = 0 OR \"FailedSubjects\" > 0)))");
                t.HasCheckConstraint("CK_AcademicTerm_Revision", "\"Revision\" > 0 AND ((\"Revision\" = 1 AND \"ChangeReason\" IS NULL AND NOT \"Withdrawn\") OR (\"Revision\" > 1 AND \"ChangeReason\" IS NOT NULL))");
                t.HasCheckConstraint("CK_AcademicTerm_Status", "\"StatusDuringTerm\" BETWEEN 0 AND 4 AND \"ConfirmedOutcome\" BETWEEN 0 AND 4 AND \"PriorWarning\" BETWEEN 0 AND 2 AND \"PriorProbation\" BETWEEN 0 AND 2");
            });
            var consultation = builder.Entity<StudentAcademicConsultation>();
            consultation.HasIndex(r => new { r.ClassOfferingId, r.EnrollmentId });
            consultation.HasOne<Enrollment>().WithMany()
                .HasForeignKey(r => new { r.EnrollmentId, r.ClassOfferingId })
                .HasPrincipalKey(e => new { e.EnrollmentId, e.ClassOfferingId })
                .OnDelete(DeleteBehavior.Restrict);
            consultation.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(r => r.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
        }

        private static void ConfigureResidencySnapshots(ModelBuilder builder)
        {
            var snapshot = builder.Entity<StudentResidencySnapshot>();
            snapshot.HasIndex(r => new { r.StudentUserId, r.StudentNumber, r.Revision }).IsUnique();
            snapshot.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(r => r.StudentUserId).OnDelete(DeleteBehavior.Restrict);
            snapshot.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(r => r.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
            snapshot.ToTable(t =>
            {
                t.HasCheckConstraint("CK_StudentResidencySnapshots_MaximumYears", "\"MaximumYears\" BETWEEN 1 AND 50");
                t.HasCheckConstraint("CK_StudentResidencySnapshots_Revision",
                    "\"Revision\" > 0 AND ((\"Revision\" = 1 AND \"ChangeReason\" IS NULL AND \"Withdrawn\" = 0) OR (\"Revision\" > 1 AND \"ChangeReason\" IS NOT NULL))");
                t.HasCheckConstraint("CK_StudentResidencySnapshots_Dates",
                    "\"FirstAdmissionDate\" < \"LastEligibleDate\" AND \"FirstAdmissionDate\" <= \"VerifiedOn\"");
            });
        }

        private static void ConfigureParticipation(ModelBuilder builder)
        {
            var opportunity = builder.Entity<ParticipationOpportunityEvent>();
            opportunity.HasIndex(e => new { e.OpportunityKey, e.Revision }).IsUnique();
            opportunity.HasIndex(e => new { e.ClassOfferingId, e.EnrollmentId });
            opportunity.HasOne<AttendanceMeeting>().WithMany()
                .HasForeignKey(e => new { e.AttendanceMeetingId, e.ClassOfferingId })
                .HasPrincipalKey(m => new { m.Id, m.ClassOfferingId })
                .OnDelete(DeleteBehavior.Restrict);
            opportunity.HasOne<Enrollment>().WithMany()
                .HasForeignKey(e => new { e.EnrollmentId, e.ClassOfferingId })
                .HasPrincipalKey(e => new { e.EnrollmentId, e.ClassOfferingId })
                .OnDelete(DeleteBehavior.Restrict);
            opportunity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(e => e.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
            opportunity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_ParticipationOpportunityEvents_Method", "\"Method\" IN (1,2,3,4,5,6,7)");
                t.HasCheckConstraint("CK_ParticipationOpportunityEvents_Outcome", "\"Outcome\" IN (1,2,3,4,5)");
                t.HasCheckConstraint("CK_ParticipationOpportunityEvents_Revision",
                    "\"Revision\" > 0 AND ((\"Revision\" = 1 AND \"ChangeReason\" IS NULL AND \"Outcome\" <> 5) OR (\"Revision\" > 1 AND \"ChangeReason\" IS NOT NULL))");
            });
        }

        private static void ConfigureFacultyMeetingReports(ModelBuilder builder)
        {
            var r = builder.Entity<FacultyMeetingReport>();
            r.HasOne<AttendanceMeeting>().WithMany()
                .HasForeignKey(x => new { x.AttendanceMeetingId, x.ClassOfferingId })
                .HasPrincipalKey(x => new { x.Id, x.ClassOfferingId }).OnDelete(DeleteBehavior.Restrict);
            r.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
            r.HasIndex(x => new { x.AttendanceMeetingId, x.Revision }).IsUnique();
            r.HasIndex(x => x.ClassOfferingId);
            r.ToTable(t => {
                t.HasCheckConstraint("CK_FacultyMeetingReports_Mode", "\"Mode\" IN (1,2)");
                t.HasCheckConstraint("CK_FacultyMeetingReports_Revision", "\"Revision\" > 0");
            });
        }

        private void ProtectFacultyMeetingReports()
        {
            foreach (var entry in ChangeTracker.Entries<FacultyMeetingReport>())
            {
                if (entry.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException("Faculty meeting report revisions are append-only.");
                if (entry.State != EntityState.Added) continue;
                var r = entry.Entity;
                if (r.AttendanceMeetingId <= 0 || r.ClassOfferingId <= 0 || r.Revision <= 0 ||
                    !Enum.IsDefined(r.Mode) || r.RecordedAtUtc == default ||
                    string.IsNullOrWhiteSpace(r.RecordedByUserId) || r.Accomplishment?.Length > 1000)
                    throw new InvalidOperationException("Invalid faculty meeting report.");
            }
        }


        private static void ConfigureAttendance(ModelBuilder builder)
        {
            var policy = builder.Entity<AttendancePolicy>();

            policy.HasIndex(p => new { p.Name, p.Version }).IsUnique();
            policy.Property(p => p.CountingMethod).HasDefaultValue(AttendanceCountingMethod.Accumulated);
            policy.Property(p => p.AbsenceWarningThreshold).HasPrecision(10, 2);
            policy.Property(p => p.AbsenceDropReviewThreshold).HasPrecision(10, 2);
            policy.Property(p => p.AbsenceUnitsPerLateGroup).HasPrecision(10, 2);
            policy.Property(p => p.PublishedAtUtc).IsConcurrencyToken();
            policy.Property(p => p.RetiredAtUtc).IsConcurrencyToken();

            policy.HasOne(p => p.CreatedByUser).WithMany()
                .HasForeignKey(p => p.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            policy.HasOne(p => p.PublishedByUser).WithMany()
                .HasForeignKey(p => p.PublishedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            policy.HasOne(p => p.RetiredByUser).WithMany()
                .HasForeignKey(p => p.RetiredByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            var assignment = builder.Entity<ClassAttendancePolicy>();

            assignment.HasKey(a => a.ClassOfferingId);
            assignment.Property(a => a.ClassOfferingId).ValueGeneratedNever();
            assignment.HasOne(a => a.ClassOffering).WithOne()
                .HasForeignKey<ClassAttendancePolicy>(a => a.ClassOfferingId)
                .OnDelete(DeleteBehavior.Restrict);
            assignment.HasOne(a => a.AttendancePolicy).WithMany()
                .HasForeignKey(a => a.AttendancePolicyId)
                .OnDelete(DeleteBehavior.Restrict);
            assignment.HasOne(a => a.AssignedByUser).WithMany()
                .HasForeignKey(a => a.AssignedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            assignment.Property(a => a.AttendancePolicyId).IsConcurrencyToken();
            assignment.Property(a => a.AssignedAtUtc).IsConcurrencyToken();

            var policyChange = builder.Entity<ClassAttendancePolicyChange>();
            policyChange.HasOne<ClassAttendancePolicy>().WithMany()
                .HasForeignKey(c => c.ClassOfferingId).OnDelete(DeleteBehavior.Restrict);
            policyChange.HasOne(c => c.PreviousPolicy).WithMany()
                .HasForeignKey(c => c.PreviousPolicyId).OnDelete(DeleteBehavior.Restrict);
            policyChange.HasOne(c => c.NewPolicy).WithMany()
                .HasForeignKey(c => c.NewPolicyId).OnDelete(DeleteBehavior.Restrict);
            policyChange.HasOne(c => c.PreviousAssignedByUser).WithMany()
                .HasForeignKey(c => c.PreviousAssignedByUserId).OnDelete(DeleteBehavior.Restrict);
            policyChange.HasOne(c => c.ChangedByUser).WithMany()
                .HasForeignKey(c => c.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
            policyChange.HasIndex(c => new { c.ClassOfferingId, c.ChangedAtUtc }).IsUnique();
            policyChange.ToTable(t => t.HasCheckConstraint("CK_ClassAttendancePolicyChanges_DifferentPolicy",
                "\"PreviousPolicyId\" <> \"NewPolicyId\""));

            // Composite principal keys enforce same-class enrollment and meeting FKs.
            builder.Entity<Enrollment>()
                .HasAlternateKey(e => new { e.EnrollmentId, e.ClassOfferingId });

            var meeting = builder.Entity<AttendanceMeeting>();

            meeting.HasAlternateKey(m => new { m.Id, m.ClassOfferingId });
            meeting.HasOne(m => m.ClassOffering).WithMany()
                .HasForeignKey(m => m.ClassOfferingId)
                .OnDelete(DeleteBehavior.Restrict);
            // A policy version must be assigned before meetings are registered.
            meeting.HasOne<ClassAttendancePolicy>().WithMany()
                .HasForeignKey(m => m.ClassOfferingId)
                .OnDelete(DeleteBehavior.Restrict);

            meeting.HasOne(m => m.ReplacesMeeting).WithMany()
                .HasForeignKey(m => new { m.ReplacesMeetingId, m.ClassOfferingId })
                .HasPrincipalKey(m => new { m.Id, m.ClassOfferingId })
                .OnDelete(DeleteBehavior.Restrict);
            meeting.HasOne(m => m.CreatedByUser).WithMany()
                .HasForeignKey(m => m.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            meeting.HasOne(m => m.UpdatedByUser).WithMany()
                .HasForeignKey(m => m.UpdatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            meeting.HasOne(m => m.ConductedByUser).WithMany()
                .HasForeignKey(m => m.ConductedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            meeting.HasOne(m => m.CancelledByUser).WithMany()
                .HasForeignKey(m => m.CancelledByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            // A cancelled meeting remains in history but does not occupy the slot.
            meeting.HasIndex(m => new { m.ClassOfferingId, m.MeetingDate, m.StartTime })
                .HasDatabaseName("UX_AttendanceMeetings_ActiveSlot")
                .IsUnique().HasFilter("\"Status\" <> 2");
            meeting.Property(m => m.Status).IsConcurrencyToken();
            meeting.Property(m => m.UpdatedAtUtc).IsConcurrencyToken();

            meeting.ToTable(t =>
            {
                t.HasCheckConstraint("CK_AttendanceMeetings_Status",
                    "\"Status\" IN (0, 1, 2)");
                t.HasCheckConstraint("CK_AttendanceMeetings_Time",
                    "\"EndTime\" > \"StartTime\"");
            });

            var record = builder.Entity<AttendanceRecord>();

            record.HasOne(r => r.AttendanceMeeting)
                .WithMany(m => m.AttendanceRecords)
                .HasForeignKey(r => new { r.AttendanceMeetingId, r.ClassOfferingId })
                .HasPrincipalKey(m => new { m.Id, m.ClassOfferingId })
                .OnDelete(DeleteBehavior.Restrict);
            record.HasOne(r => r.Enrollment).WithMany()
                .HasForeignKey(r => new { r.EnrollmentId, r.ClassOfferingId })
                .HasPrincipalKey(e => new { e.EnrollmentId, e.ClassOfferingId })
                .OnDelete(DeleteBehavior.Restrict);
            record.HasOne(r => r.RecordedByUser).WithMany()
                .HasForeignKey(r => r.RecordedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            record.HasOne(r => r.UpdatedByUser).WithMany()
                .HasForeignKey(r => r.UpdatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);

            record.HasIndex(r => new { r.AttendanceMeetingId, r.EnrollmentId })
                .HasDatabaseName("UX_AttendanceRecords_Meeting_Enrollment")
                .IsUnique();
            record.Property(r => r.Status).IsConcurrencyToken();
            record.Property(r => r.UpdatedAtUtc).IsConcurrencyToken();
            record.ToTable(t => t.HasCheckConstraint(
                "CK_AttendanceRecords_Status", "\"Status\" IN (0, 1, 2, 3, 4)"));

            var history = builder.Entity<AttendanceCorrectionHistory>();
            history.HasOne(h => h.AttendanceRecord).WithMany()
                .HasForeignKey(h => h.AttendanceRecordId)
                .OnDelete(DeleteBehavior.Restrict);
            history.HasOne(h => h.ChangedByUser).WithMany()
                .HasForeignKey(h => h.ChangedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            history.HasIndex(h => new { h.AttendanceRecordId, h.ChangedAtUtc });
            history.ToTable(t => t.HasCheckConstraint(
                "CK_AttendanceCorrectionHistories_Status",
                "\"PreviousStatus\" IN (0, 1, 2, 3, 4) AND \"NewStatus\" IN (0, 1, 2, 3, 4)"));
        }


        // ==================================================
        // NORMALIZE CODES BEFORE SAVING
        // ==================================================

        private void NormalizeCodes()
        {
            foreach (var entry in ChangeTracker
                .Entries<AcademicProgram>()
                .Where(e =>
                    e.State == EntityState.Added ||
                    e.State == EntityState.Modified))
            {
                entry.Entity.Code =
                    entry.Entity.Code.Trim().ToUpperInvariant();
            }

            foreach (var entry in ChangeTracker
                .Entries<CurriculumVersion>()
                .Where(e =>
                    e.State == EntityState.Added ||
                    e.State == EntityState.Modified))
            {
                entry.Entity.Code =
                    entry.Entity.Code.Trim().ToUpperInvariant();
            }

            foreach (var entry in ChangeTracker
                .Entries<SubjectCatalog>()
                .Where(e =>
                    e.State == EntityState.Added ||
                    e.State == EntityState.Modified))
            {
                entry.Entity.SubjectCode =
                    entry.Entity.SubjectCode.Trim();

                entry.Entity.NormalizedSubjectCode =
                    entry.Entity.SubjectCode.ToUpperInvariant();
            }
        }


        // Only the authorized, fresh-scope assessment service may write
        // maximum confirmation metadata or open an assessment for encoding.
        private readonly HashSet<AssessmentScoreRecord> _authorizedFirstScores = new();

        // Only the authorized, transactional first-entry service calls this method.
        internal void AuthorizeFirstAssessmentScore(AssessmentScoreRecord record)
        {
            if (Database.CurrentTransaction is null || record.Id != 0 ||
                record.ClassOfferingId <= 0 || record.EnrollmentId <= 0 ||
                record.ComponentItemId <= 0 || record.GradingConfigurationRevisionId <= 0)
                throw new InvalidOperationException("First-entry score authorization requires a transaction and a valid assessment.");
            _authorizedFirstScores.Add(record);
        }

        private readonly HashSet<AssessmentScoreCorrection> _authorizedScoreCorrections = new();

        internal void AuthorizeAssessmentScoreCorrection(AssessmentScoreCorrection correction)
        {
            if (Database.CurrentTransaction is null || correction.Id != 0 ||
                correction.AssessmentScoreRecordId <= 0 || correction.CorrectionNumber <= 0 ||
                string.IsNullOrWhiteSpace(correction.CorrectedByUserId) ||
                correction.CorrectedAtUtc == default)
                throw new InvalidOperationException("Score corrections require an authorized transaction.");
            _authorizedScoreCorrections.Add(correction);
        }

        private readonly HashSet<int> _authorizedAssessmentSetupItems = new();

        internal void AuthorizeAssessmentSetup(int itemId)
        {
            if (itemId <= 0 || Database.CurrentTransaction is null)
                throw new InvalidOperationException(
                    "Assessment setup requires an existing item and a transaction.");

            _authorizedAssessmentSetupItems.Add(itemId);
        }


        // ==================================================
        // RETAIN STUDENT ASSESSMENT EVIDENCE
        // ==================================================
        // Interim protections until the full score-correction and grade-impact
        // audit workflows are implemented. Existing rows (including zero and
        // null scores) must not disappear or move to another student/assessment.
        private void ProtectAssessmentEvidence()
        {
            ChangeTracker.DetectChanges();
            ChangeTracker.CascadeChanges();

            bool Changed(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry,
                string propertyName)
            {
                var property = entry.Property(propertyName);
                return property.IsModified &&
                    !Equals(property.OriginalValue, property.CurrentValue);
            }

            bool ForeignKeyChanged(
                Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry) =>
                entry.Metadata.GetForeignKeys().SelectMany(f => f.Properties)
                    .Any(p => Changed(entry, p.Name));

            // Original entries and correction snapshots are append-only.
            foreach (var entry in ChangeTracker.Entries<AssessmentScoreRecord>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (Database.CurrentTransaction is null || !_authorizedFirstScores.Remove(entry.Entity))
                        throw new InvalidOperationException("Use the authorized Version 2 score-encoding page.");
                }
                else if (entry.State == EntityState.Deleted || entry.State == EntityState.Modified)
                    throw new InvalidOperationException("Saved assessment scores cannot be changed or deleted without audited correction.");
            }

            foreach (var entry in ChangeTracker.Entries<AssessmentScoreCorrection>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (Database.CurrentTransaction is null ||
                        !_authorizedScoreCorrections.Remove(entry.Entity))
                        throw new InvalidOperationException("Use the authorized teacher score-correction page.");
                }
                else if (entry.State == EntityState.Deleted || entry.State == EntityState.Modified)
                    throw new InvalidOperationException("Score correction history cannot be changed or deleted.");
            }

            // A graded enrollment can be claimed for the first time, but must not
            // be reassigned, unlinked, renamed or removed after evidence is saved.
            foreach (var entry in ChangeTracker.Entries<Enrollment>())
            {
                if (entry.State != EntityState.Modified && entry.State != EntityState.Deleted)
                    continue;
                if (!AssessmentScoreRecords.Any(r => r.EnrollmentId == entry.Entity.EnrollmentId))
                    continue;
                if (entry.State == EntityState.Deleted ||
                    Changed(entry, nameof(Enrollment.ClassOfferingId)) ||
                    Changed(entry, nameof(Enrollment.StudentNo)) ||
                    Changed(entry, nameof(Enrollment.StudentName)) ||
                    (Changed(entry, nameof(Enrollment.StudentUserId)) &&
                        !string.IsNullOrWhiteSpace(entry.Property(x => x.StudentUserId).OriginalValue)))
                    throw new InvalidOperationException("An enrollment with assessment records cannot be removed, reassigned or unlinked.");
            }

            foreach (var entry in ChangeTracker.Entries<ScoreEntry>())
            {
                // Temporary hold: legacy encoders must not store old percentage
                // values as raw scores before the V2 enrollment-based workflow exists.
                if (entry.State == EntityState.Added ||
                    (entry.State == EntityState.Modified &&
                     Changed(entry, nameof(ScoreEntry.Score)) &&
                     !entry.Property(x => x.Score).OriginalValue.HasValue))
                    throw new InvalidOperationException(
                        "Initial score encoding is paused until the authorized Version 2 raw-score workflow is available.");

                if (entry.State == EntityState.Deleted)
                    throw new InvalidOperationException(
                        "Encoded score records cannot be permanently deleted.");

                if (entry.State != EntityState.Modified)
                    continue;

                if (Changed(entry, nameof(ScoreEntry.ComponentItemId)) ||
                    Changed(entry, nameof(ScoreEntry.StudentUserId)))
                    throw new InvalidOperationException(
                        "A score record cannot be reassigned to another student or assessment.");

                // A previously blank row may receive its first score. Existing
                // scores must wait for the justified, audited correction workflow.
                if (entry.Property(x => x.Score).OriginalValue.HasValue &&
                    entry.Properties.Any(p => Changed(entry, p.Metadata.Name)))
                    throw new InvalidOperationException(
                        "Changing an existing score requires the score-correction audit workflow.");
            }

            foreach (var entry in ChangeTracker.Entries<LabActivitySubmission>())
            {
                if (entry.State == EntityState.Added)
                    throw new InvalidOperationException(
                        "Laboratory score encoding is paused until the authorized Version 2 workflow is available.");

                if (entry.State == EntityState.Deleted)
                    throw new InvalidOperationException(
                        "Laboratory submissions cannot be permanently deleted.");

                if (entry.State == EntityState.Modified &&
                    entry.Properties.Any(p => Changed(entry, p.Metadata.Name)))
                    throw new InvalidOperationException(
                        "Changing an existing laboratory submission requires the audited correction workflow.");
            }

            foreach (var entry in ChangeTracker.Entries<LabRubricScore>())
            {
                if (entry.State == EntityState.Added)
                    throw new InvalidOperationException(
                        "Laboratory rubric encoding is paused until the authorized Version 2 workflow is available.");

                if (entry.State == EntityState.Deleted)
                    throw new InvalidOperationException(
                        "Laboratory rubric scores cannot be permanently deleted.");

                if (entry.State == EntityState.Modified &&
                    entry.Properties.Any(p => Changed(entry, p.Metadata.Name)))
                    throw new InvalidOperationException(
                        "Changing an existing rubric score requires the audited correction workflow.");
            }

            // Avoid removing a scored rubric criterion through an untracked
            // database cascade. Retirement/editing of criteria is a later workflow.
            foreach (var entry in ChangeTracker.Entries<LabRubricCriterion>())
            {
                if (entry.State == EntityState.Deleted)
                    throw new InvalidOperationException(
                        "Laboratory rubric criteria cannot be deleted until the audited retirement workflow is available.");
                if (entry.State == EntityState.Modified && ForeignKeyChanged(entry))
                    throw new InvalidOperationException(
                        "A laboratory rubric criterion cannot be moved to a different grading component.");
            }

            // Check parent records as well: dependent score rows are not always
            // loaded when a legacy page attempts to remove a class or item.
            bool HasEvidence(IQueryable<ComponentItem> items)
            {
                var ids = items.Select(i => i.ComponentItemId);
                return ScoreEntries.Any(s => ids.Contains(s.ComponentItemId)) ||
                    LabActivitySubmissions.Any(s => ids.Contains(s.ComponentItemId)) ||
                    AssessmentScoreRecords.Any(s => ids.Contains(s.ComponentItemId));
            }

            foreach (var entry in ChangeTracker.Entries<ComponentItem>())
            {
                var item = entry.Entity;

                if (entry.State == EntityState.Added &&
                    (item.IsMaxScoreConfirmed || item.IsOpenForEncoding ||
                     item.MaxScoreConfirmedAtUtc.HasValue ||
                     item.MaxScoreConfirmedByUserId is not null ||
                     item.WeeklyStatus != WeeklyActivityStatus.Unrecorded ||
                     item.ActivityTitle is not null || item.ActivityRemarks is not null ||
                     item.ActivityRecordedByUserId is not null || item.ActivityRecordedAtUtc.HasValue ||
                     item.SubmissionDeadlineHistoryJson is not null))
                    throw new InvalidOperationException(
                        "New assessment items must begin with an unconfirmed maximum and closed encoding.");

                bool weeklyChanged = entry.State == EntityState.Modified &&
                    (Changed(entry, nameof(ComponentItem.WeeklyStatus)) ||
                     Changed(entry, nameof(ComponentItem.ActivityTitle)) ||
                     Changed(entry, nameof(ComponentItem.ActivityRemarks)) ||
                     Changed(entry, nameof(ComponentItem.ActivityRecordedByUserId)) ||
                     Changed(entry, nameof(ComponentItem.ActivityRecordedAtUtc)));

                bool deadlineChanged = entry.State == EntityState.Modified &&
                    Changed(entry, nameof(ComponentItem.SubmissionDeadlineHistoryJson));

                if (entry.State == EntityState.Modified)
                {
                    bool opening = item.IsOpenForEncoding &&
                        Changed(entry, nameof(ComponentItem.IsOpenForEncoding));

                    bool maximumSetupChanged =
                        Changed(entry, nameof(ComponentItem.MaxScore)) ||
                        Changed(entry, nameof(ComponentItem.IsMaxScoreConfirmed)) ||
                        Changed(entry, nameof(ComponentItem.MaxScoreConfirmedByUserId)) ||
                        Changed(entry, nameof(ComponentItem.MaxScoreConfirmedAtUtc));

                    if (opening || maximumSetupChanged || weeklyChanged || deadlineChanged)
                    {
                        if (!_authorizedAssessmentSetupItems.Remove(item.ComponentItemId))
                            throw new InvalidOperationException(
                                "Use the authorized teacher assessment setup page.");

                        bool isWeeklyActivity = GradingComponents.Any(c =>
                            c.GradingComponentId == item.GradingComponentId &&
                            c.ComponentType == ComponentType.Activity);

                        if (deadlineChanged)
                        {
                            if (item.IsLocked || item.IsApproved || item.IsOpenForEncoding ||
                                entry.Property(x => x.IsLocked).OriginalValue ||
                                entry.Property(x => x.IsApproved).OriginalValue ||
                                (isWeeklyActivity && !WeeklyActivityRules.IsConducted(item.WeeklyStatus)))
                                throw new InvalidOperationException("A deadline can only be recorded on an eligible, closed and unlocked assessment.");

                            AssessmentScoringRules.ValidateDeadlineAppend(
                                entry.Property(x => x.SubmissionDeadlineHistoryJson).OriginalValue,
                                item.SubmissionDeadlineHistoryJson);
                        }

                        if (weeklyChanged)
                        {
                            if (!isWeeklyActivity || item.OrderNo < 1 || item.OrderNo > 18 ||
                                item.IsLocked || item.IsApproved ||
                                entry.Property(x => x.IsLocked).OriginalValue ||
                                entry.Property(x => x.IsApproved).OriginalValue ||
                                string.IsNullOrWhiteSpace(item.ActivityRecordedByUserId) ||
                                !item.ActivityRecordedAtUtc.HasValue)
                                throw new InvalidOperationException("Invalid weekly activity documentation.");

                            WeeklyActivityRules.Validate(item.WeeklyStatus, item.ActivityTitle, item.ActivityRemarks);

                            // A change of title/status invalidates any previously confirmed maximum.
                            if (Changed(entry, nameof(ComponentItem.WeeklyStatus)) ||
                                Changed(entry, nameof(ComponentItem.ActivityTitle)))
                            {
                                if (item.IsOpenForEncoding || item.IsMaxScoreConfirmed ||
                                    item.MaxScoreConfirmedAtUtc.HasValue ||
                                    item.MaxScoreConfirmedByUserId is not null)
                                    throw new InvalidOperationException("Confirm a new maximum only after recording the weekly activity.");
                            }
                        }

                        if (isWeeklyActivity &&
                            (!WeeklyActivityRules.IsConducted(item.WeeklyStatus) ||
                             string.IsNullOrWhiteSpace(item.ActivityTitle)) &&
                            (item.IsOpenForEncoding || item.IsMaxScoreConfirmed))
                            throw new InvalidOperationException("Only conducted, titled weekly activities may be scored.");

                        bool clearingForWeekChange = weeklyChanged &&
                            !item.IsOpenForEncoding && !item.IsMaxScoreConfirmed &&
                            !item.MaxScoreConfirmedAtUtc.HasValue &&
                            item.MaxScoreConfirmedByUserId is null &&
                            !Changed(entry, nameof(ComponentItem.MaxScore));

                        if ((opening || maximumSetupChanged) && !clearingForWeekChange &&
                            (!item.IsMaxScoreConfirmed || item.MaxScore <= 0m ||
                             !item.MaxScoreConfirmedAtUtc.HasValue ||
                             string.IsNullOrWhiteSpace(item.MaxScoreConfirmedByUserId) ||
                             item.IsLocked || item.IsApproved))
                            throw new InvalidOperationException(
                                "A valid confirmed, unlocked assessment is required for setup.");
                    }

                    if (item.IsOpenForEncoding &&
                        (opening || maximumSetupChanged ||
                         Changed(entry, nameof(ComponentItem.IsLocked)) ||
                         Changed(entry, nameof(ComponentItem.IsApproved))) &&
                        (!item.IsMaxScoreConfirmed || item.MaxScore <= 0m ||
                         !item.MaxScoreConfirmedAtUtc.HasValue ||
                         string.IsNullOrWhiteSpace(item.MaxScoreConfirmedByUserId) ||
                         item.IsLocked || item.IsApproved))
                        throw new InvalidOperationException(
                            "Unconfirmed, locked or finalized assessments cannot remain open for encoding.");
                }

                // Preserve the stable week key and recorded outcomes even before
                // scores exist; corrections are made through the weekly setup service.
                bool previouslyDocumented = WeeklyActivityRules.IsDocumented(
                    entry.Property(x => x.WeeklyStatus).OriginalValue) ||
                    entry.Property(x => x.SubmissionDeadlineHistoryJson).OriginalValue is not null;
                if (previouslyDocumented &&
                    (entry.State == EntityState.Deleted ||
                     (entry.State == EntityState.Modified &&
                      (Changed(entry, nameof(ComponentItem.Label)) ||
                       Changed(entry, nameof(ComponentItem.OrderNo))))))
                    throw new InvalidOperationException(
                        "Recorded weekly activity slots cannot be deleted or renumbered.");

                if (entry.State == EntityState.Modified &&
                    Changed(entry, nameof(ComponentItem.GradingComponentId)))
                    throw new InvalidOperationException(
                        "An assessment item cannot be moved to another grading component.");

                if (entry.State == EntityState.Deleted ||
                    (entry.State == EntityState.Modified &&
                        (weeklyChanged || deadlineChanged ||
                         Changed(entry, nameof(ComponentItem.MaxScore)) ||
                         Changed(entry, nameof(ComponentItem.IsMaxScoreConfirmed)) ||
                         Changed(entry, nameof(ComponentItem.MaxScoreConfirmedAtUtc)) ||
                         Changed(entry, nameof(ComponentItem.MaxScoreConfirmedByUserId)) ||
                         Changed(entry, nameof(ComponentItem.Period)) ||
                         Changed(entry, nameof(ComponentItem.Kind)))))
                {
                    if (HasEvidence(ComponentItems.Where(i =>
                            i.ComponentItemId == item.ComponentItemId)))
                        throw new InvalidOperationException(
                            "An assessment with student records cannot be deleted or have its scoring basis changed.");
                }
            }

            foreach (var entry in ChangeTracker.Entries<GradingComponent>())
            {
                var component = entry.Entity;
                if (entry.State == EntityState.Modified &&
                    (Changed(entry, nameof(GradingComponent.ClassOfferingId)) ||
                     Changed(entry, nameof(GradingComponent.ComponentType))))
                    throw new InvalidOperationException(
                        "A grading component cannot be moved or converted into another component type.");

                if (entry.State != EntityState.Deleted &&
                    !(entry.State == EntityState.Modified &&
                        (Changed(entry, nameof(GradingComponent.IsEnabled)) ||
                         Changed(entry, nameof(GradingComponent.WeightPercent)))))
                    continue;

                bool weightedAttendance =
                    component.ComponentType == ComponentType.Attendance &&
                    entry.Property(x => x.IsEnabled).OriginalValue &&
                    entry.Property(x => x.WeightPercent).OriginalValue > 0m;

                if (HasEvidence(ComponentItems.Where(i =>
                        i.GradingComponentId == component.GradingComponentId)) ||
                    (weightedAttendance && AttendanceRecords.Any(r =>
                        r.ClassOfferingId == component.ClassOfferingId)))
                    throw new InvalidOperationException(
                        "A grading component containing student records cannot be deleted or directly reweighted. " +
                        "Use the approved revision and grade-impact audit workflow.");
            }

            foreach (var entry in ChangeTracker.Entries<ClassOffering>())
            {
                if (entry.State != EntityState.Deleted)
                    continue;

                int id = entry.Entity.ClassOfferingId;

                if (HasEvidence(ComponentItems.Where(i =>
                        i.GradingComponent != null &&
                        i.GradingComponent.ClassOfferingId == id)) ||
                    AttendanceRecords.Any(r => r.ClassOfferingId == id) ||
                    GradingConfigurationRevisions.Any(r => r.ClassOfferingId == id))
                    throw new InvalidOperationException(
                        "A class with grading history or student assessment records cannot be deleted.");
            }

            foreach (var entry in ChangeTracker.Entries<ApplicationUser>())
            {
                if (entry.State != EntityState.Deleted)
                    continue;

                var id = entry.Entity.Id;
                if (ScoreEntries.Any(s => s.StudentUserId == id) ||
                    LabActivitySubmissions.Any(s => s.StudentUserId == id) ||
                    AssessmentScoreRecords.Any(s => s.EncodedByUserId == id) ||
                    AssessmentScoreCorrections.Any(c => c.CorrectedByUserId == id) ||
                    AssessmentScoreRecords.Any(s => Enrollments.Any(e =>
                        e.EnrollmentId == s.EnrollmentId && e.StudentUserId == id)))
                    throw new InvalidOperationException(
                        "An account linked to student assessment records cannot be permanently deleted.");
            }
        }


        // ==================================================
        // PROTECT GRADING CONFIGURATION HISTORY
        // ==================================================

        private void ProtectGradingConfigurationHistory()
        {
            foreach (var entry in ChangeTracker.Entries<GradingConfigurationRevision>())
            {
                var revision = entry.Entity;

                if (entry.State == EntityState.Deleted)
                    throw new InvalidOperationException(
                        "Grading configuration revisions cannot be permanently deleted.");

                if (entry.State != EntityState.Added &&
                    entry.State != EntityState.Modified)
                    continue;

                ValidateGradingRevisionLifecycle(revision);

                if (entry.State == EntityState.Added)
                {
                    if (revision.Status != GradingConfigurationStatus.Draft)
                        throw new InvalidOperationException(
                            "A new grading configuration revision must start as a draft.");

                    continue;
                }

                var previousStatus = entry.Property(r => r.Status).OriginalValue;
                var currentStatus = revision.Status;

                var previousUpdated = entry.Property(r => r.UpdatedAtUtc).OriginalValue
                    ?? entry.Property(r => r.CreatedAtUtc).OriginalValue;

                if (revision.UpdatedAtUtc!.Value <= previousUpdated)
                    throw new InvalidOperationException(
                        "Grading revision updates must have a new timestamp.");

                // All other properties, including identity, class, department,
                // revision number, predecessor and earlier lifecycle evidence,
                // remain immutable unless explicitly permitted below.
                var allowed = new HashSet<string>(StringComparer.Ordinal)
                {
                    nameof(GradingConfigurationRevision.Status),
                    nameof(GradingConfigurationRevision.UpdatedAtUtc)
                };

                if (previousStatus == GradingConfigurationStatus.Draft &&
                    currentStatus == GradingConfigurationStatus.Draft)
                {
                    allowed.Add(nameof(GradingConfigurationRevision.ConfigurationJson));
                    allowed.Add(nameof(GradingConfigurationRevision.OpenAllItemsForEncoding));
                    allowed.Add(nameof(GradingConfigurationRevision.ChangeJustification));
                }
                else if (previousStatus == GradingConfigurationStatus.Draft &&
                         currentStatus == GradingConfigurationStatus.PendingApproval)
                {
                    // Submission freezes the exact saved draft.
                    allowed.Add(nameof(GradingConfigurationRevision.SubmittedByUserId));
                    allowed.Add(nameof(GradingConfigurationRevision.SubmittedAtUtc));
                }
                else if (previousStatus == GradingConfigurationStatus.PendingApproval &&
                         (currentStatus == GradingConfigurationStatus.Approved ||
                          currentStatus == GradingConfigurationStatus.Returned ||
                          currentStatus == GradingConfigurationStatus.Rejected))
                {
                    allowed.Add(nameof(GradingConfigurationRevision.ReviewedByUserId));
                    allowed.Add(nameof(GradingConfigurationRevision.ReviewedAtUtc));
                    allowed.Add(nameof(GradingConfigurationRevision.ReviewRemarks));
                    allowed.Add(nameof(GradingConfigurationRevision.ResponsibilityAcknowledged));
                    allowed.Add(nameof(GradingConfigurationRevision.ResponsibilityStatement));
                }
                else if (previousStatus == GradingConfigurationStatus.Approved &&
                         currentStatus == GradingConfigurationStatus.Approved)
                {
                    // Only the first presentation record may be added
                    // while the configuration remains Approved.
                    if (entry.Property(r => r.PresentedByUserId).OriginalValue is not null ||
                        entry.Property(r => r.PresentedAtUtc).OriginalValue.HasValue ||
                        entry.Property(r => r.PresentationRecordedAtUtc).OriginalValue.HasValue ||
                        entry.Property(r => r.PresentationRemarks).OriginalValue is not null ||
                        !revision.PresentationRecordedAtUtc.HasValue)
                        throw new InvalidOperationException(
                            "An approved revision's presentation record cannot be overwritten.");

                    allowed.Add(nameof(GradingConfigurationRevision.PresentedByUserId));
                    allowed.Add(nameof(GradingConfigurationRevision.PresentedAtUtc));
                    allowed.Add(nameof(GradingConfigurationRevision.PresentationRecordedAtUtc));
                    allowed.Add(nameof(GradingConfigurationRevision.PresentationRemarks));
                }
                else if (previousStatus == GradingConfigurationStatus.Approved &&
                         currentStatus == GradingConfigurationStatus.Locked)
                {
                    if (!entry.Property(r => r.PresentationRecordedAtUtc)
                        .OriginalValue.HasValue)
                        throw new InvalidOperationException(
                            "Record presentation before activating a grading configuration.");

                    allowed.Add(nameof(GradingConfigurationRevision.ActivatedAtUtc));
                    allowed.Add(nameof(GradingConfigurationRevision.LockedAtUtc));
                }
                else if (previousStatus == GradingConfigurationStatus.Locked &&
                         currentStatus == GradingConfigurationStatus.Superseded)
                {
                    allowed.Add(nameof(GradingConfigurationRevision.SupersededAtUtc));
                }
                else
                {
                    // Returned, rejected and superseded revisions are final.
                    // A new revision must be created rather than editing them.
                    throw new InvalidOperationException(
                        $"Invalid grading revision transition: {previousStatus} to {currentStatus}.");
                }

                var protectedField = entry.Properties.FirstOrDefault(p =>
                    p.IsModified && !allowed.Contains(p.Metadata.Name));

                if (protectedField is not null)
                    throw new InvalidOperationException(
                        $"The grading revision field {protectedField.Metadata.Name} " +
                        "cannot be changed at this workflow stage.");
            }
        }

        // Validate the coherence of the lifecycle evidence in addition
        // to protecting the submitted configuration snapshot.
        // Authorization and review routing are still enforced by services.
        private static void ValidateGradingRevisionLifecycle(
            GradingConfigurationRevision revision)
        {
            if (revision.ClassOfferingId <= 0 ||
                revision.DepartmentId <= 0 ||
                revision.RevisionNumber <= 0 ||
                (revision.RevisionNumber == 1 && revision.PreviousRevisionId.HasValue) ||
                (revision.RevisionNumber > 1 && !revision.PreviousRevisionId.HasValue) ||
                string.IsNullOrWhiteSpace(revision.CreatedByUserId) ||
                string.IsNullOrWhiteSpace(revision.ConfigurationJson) ||
                revision.CreatedAtUtc == default ||
                !revision.UpdatedAtUtc.HasValue ||
                revision.UpdatedAtUtc.Value < revision.CreatedAtUtc)
                throw new InvalidOperationException(
                    "The grading revision identity, snapshot or timestamps are incomplete.");

            if ((revision.ChangeJustification?.Length ?? 0) > 4000 ||
                (revision.ReviewRemarks?.Length ?? 0) > 4000 ||
                (revision.ResponsibilityStatement?.Length ?? 0) > 2000 ||
                (revision.PresentationRemarks?.Length ?? 0) > 2000)
                throw new InvalidOperationException(
                    "Grading revision remarks or accountability statements exceed their allowed length.");

            var updated = revision.UpdatedAtUtc.Value;

            var noSubmission =
                revision.SubmittedByUserId is null &&
                !revision.SubmittedAtUtc.HasValue;

            var validSubmission =
                revision.SubmittedByUserId == revision.CreatedByUserId &&
                revision.SubmittedAtUtc.HasValue &&
                revision.SubmittedAtUtc.Value >= revision.CreatedAtUtc &&
                revision.SubmittedAtUtc.Value <= updated;

            var noReview =
                revision.ReviewedByUserId is null &&
                !revision.ReviewedAtUtc.HasValue &&
                revision.ReviewRemarks is null &&
                !revision.ResponsibilityAcknowledged &&
                revision.ResponsibilityStatement is null;

            var validReview =
                validSubmission &&
                !string.IsNullOrWhiteSpace(revision.ReviewedByUserId) &&
                revision.ReviewedByUserId != revision.CreatedByUserId &&
                revision.ReviewedByUserId != revision.SubmittedByUserId &&
                revision.ReviewedAtUtc.HasValue &&
                revision.ReviewedAtUtc.Value >= revision.SubmittedAtUtc!.Value &&
                revision.ReviewedAtUtc.Value <= updated;

            var approvedReview =
                validReview &&
                revision.ResponsibilityAcknowledged &&
                !string.IsNullOrWhiteSpace(revision.ResponsibilityStatement);

            var unapprovedReview =
                validReview &&
                !string.IsNullOrWhiteSpace(revision.ReviewRemarks) &&
                !revision.ResponsibilityAcknowledged &&
                revision.ResponsibilityStatement is null;

            var noPresentation =
                revision.PresentedByUserId is null &&
                !revision.PresentedAtUtc.HasValue &&
                !revision.PresentationRecordedAtUtc.HasValue &&
                revision.PresentationRemarks is null;

            var validPresentation =
                approvedReview &&
                revision.PresentedByUserId == revision.SubmittedByUserId &&
                revision.PresentedAtUtc.HasValue &&
                revision.PresentationRecordedAtUtc.HasValue &&
                revision.PresentedAtUtc.Value >= revision.ReviewedAtUtc!.Value &&
                revision.PresentationRecordedAtUtc.Value >= revision.PresentedAtUtc.Value &&
                revision.PresentationRecordedAtUtc.Value <= updated;

            var noActivation =
                !revision.ActivatedAtUtc.HasValue &&
                !revision.LockedAtUtc.HasValue;

            var validActivation =
                validPresentation &&
                revision.ActivatedAtUtc.HasValue &&
                revision.LockedAtUtc.HasValue &&
                revision.ActivatedAtUtc.Value == revision.LockedAtUtc.Value &&
                revision.ActivatedAtUtc.Value >= revision.PresentationRecordedAtUtc!.Value &&
                revision.ActivatedAtUtc.Value <= updated;

            var noSuperseding = !revision.SupersededAtUtc.HasValue;

            var validSuperseding =
                validActivation &&
                revision.SupersededAtUtc.HasValue &&
                revision.SupersededAtUtc.Value >= revision.LockedAtUtc!.Value &&
                revision.SupersededAtUtc.Value <= updated;

            var lifecycleIsValid = revision.Status switch
            {
                GradingConfigurationStatus.Draft =>
                    noSubmission && noReview && noPresentation &&
                    noActivation && noSuperseding,

                GradingConfigurationStatus.PendingApproval =>
                    validSubmission && noReview && noPresentation &&
                    noActivation && noSuperseding,

                GradingConfigurationStatus.Returned or
                GradingConfigurationStatus.Rejected =>
                    unapprovedReview && noPresentation &&
                    noActivation && noSuperseding,

                GradingConfigurationStatus.Approved =>
                    approvedReview && (noPresentation || validPresentation) &&
                    noActivation && noSuperseding,

                GradingConfigurationStatus.Locked =>
                    validActivation && noSuperseding,

                GradingConfigurationStatus.Superseded =>
                    validSuperseding,

                _ => false
            };

            if (!lifecycleIsValid)
                throw new InvalidOperationException(
                    $"The grading revision has inconsistent evidence for status {revision.Status}.");
        }


        // ==================================================
        // PROTECT DEPARTMENT HEAD ASSIGNMENT HISTORY
        // ==================================================

        private void ProtectDepartmentHeadAssignmentHistory()
        {
            foreach (var entry in ChangeTracker
                .Entries<DepartmentHeadAssignment>())
            {
                var assignment = entry.Entity;

                if (entry.State == EntityState.Deleted)
                {
                    throw new InvalidOperationException(
                        "Department head assignments cannot be permanently deleted. " +
                        "End the assignment instead.");
                }

                if (entry.State == EntityState.Added)
                {
                    if (assignment.DepartmentId <= 0 ||
                        string.IsNullOrWhiteSpace(assignment.UserId) ||
                        string.IsNullOrWhiteSpace(assignment.AssignedByUserId) ||
                        assignment.AssignedAtUtc == default)
                    {
                        throw new InvalidOperationException(
                            "Complete department head assignment information is required.");
                    }

                    if (assignment.EndedAtUtc is not null ||
                        assignment.EndedByUserId is not null ||
                        assignment.EndReason is not null)
                    {
                        throw new InvalidOperationException(
                            "A new department head assignment must start as active.");
                    }
                }

                if (entry.State != EntityState.Modified)
                    continue;

                if (entry.Property(a => a.EndedAtUtc).OriginalValue.HasValue)
                {
                    throw new InvalidOperationException(
                        "An ended department head assignment cannot be modified.");
                }

                if (entry.Property(a => a.DepartmentId).IsModified ||
                    entry.Property(a => a.UserId).IsModified ||
                    entry.Property(a => a.AssignedByUserId).IsModified ||
                    entry.Property(a => a.AssignedAtUtc).IsModified)
                {
                    throw new InvalidOperationException(
                        "Original department head designation information is immutable.");
                }

                // An active record may be ended, but not overwritten.
                if (!assignment.EndedAtUtc.HasValue ||
                    assignment.EndedAtUtc.Value < assignment.AssignedAtUtc ||
                    string.IsNullOrWhiteSpace(assignment.EndedByUserId) ||
                    string.IsNullOrWhiteSpace(assignment.EndReason) ||
                    assignment.EndReason.Length > 1000)
                {
                    throw new InvalidOperationException(
                        "Ending an assignment requires a valid end time, " +
                        "authorized actor and reason of up to 1000 characters.");
                }
            }
        }


        // ==================================================
        // PROTECT COLLEGE SECRETARY ASSIGNMENT HISTORY
        // ==================================================

        private void ProtectCollegeSecretaryAssignmentHistory()
        {
            foreach (var entry in ChangeTracker
                .Entries<CollegeSecretaryAssignment>())
            {
                var assignment = entry.Entity;

                if (entry.State == EntityState.Deleted)
                {
                    throw new InvalidOperationException(
                        "College secretary assignments cannot be permanently deleted. " +
                        "End the assignment instead.");
                }

                if (entry.State == EntityState.Added)
                {
                    if (assignment.CollegeId <= 0 ||
                        string.IsNullOrWhiteSpace(assignment.UserId) ||
                        string.IsNullOrWhiteSpace(assignment.AssignedByUserId) ||
                        assignment.AssignedAtUtc == default)
                    {
                        throw new InvalidOperationException(
                            "Complete college secretary assignment information is required.");
                    }

                    if (assignment.EndedAtUtc is not null ||
                        assignment.EndedByUserId is not null ||
                        assignment.EndReason is not null)
                    {
                        throw new InvalidOperationException(
                            "A new college secretary assignment must start as active.");
                    }
                }

                if (entry.State != EntityState.Modified)
                    continue;

                if (entry.Property(a => a.EndedAtUtc).OriginalValue.HasValue)
                {
                    throw new InvalidOperationException(
                        "An ended college secretary assignment cannot be modified.");
                }

                if (entry.Property(a => a.CollegeId).IsModified ||
                    entry.Property(a => a.UserId).IsModified ||
                    entry.Property(a => a.AssignedByUserId).IsModified ||
                    entry.Property(a => a.AssignedAtUtc).IsModified)
                {
                    throw new InvalidOperationException(
                        "Original college secretary designation information is immutable.");
                }

                // An active record may be ended, but not overwritten.
                if (!assignment.EndedAtUtc.HasValue ||
                    assignment.EndedAtUtc.Value < assignment.AssignedAtUtc ||
                    string.IsNullOrWhiteSpace(assignment.EndedByUserId) ||
                    string.IsNullOrWhiteSpace(assignment.EndReason) ||
                    assignment.EndReason.Length > 1000)
                {
                    throw new InvalidOperationException(
                        "Ending an assignment requires a valid end time, " +
                        "authorized actor and reason of up to 1000 characters.");
                }
            }
        }


        // ==================================================
        // PROTECT ATTENDANCE POLICY AND RECORD HISTORY
        // ==================================================
        // Only the administrator service may authorize an atomic policy revision.
        private readonly HashSet<int> _authorizedAttendancePolicyChanges = new();
        internal void AuthorizeAttendancePolicyChange(int classId) =>
            _authorizedAttendancePolicyChanges.Add(classId);

        private void ProtectAttendanceHistory()
        {
            foreach (var entry in ChangeTracker.Entries<AttendancePolicy>())
            {
                var p = entry.Entity;

                if (entry.State == EntityState.Deleted)
                    throw new InvalidOperationException(
                        "Attendance policies cannot be permanently deleted.");

                if (entry.State != EntityState.Added &&
                    entry.State != EntityState.Modified)
                    continue;

                Validator.ValidateObject(p, new ValidationContext(p), true);

                if (decimal.Round(p.AbsenceWarningThreshold, 2) != p.AbsenceWarningThreshold ||
                    decimal.Round(p.AbsenceDropReviewThreshold, 2) != p.AbsenceDropReviewThreshold ||
                    (p.AbsenceUnitsPerLateGroup is decimal units && decimal.Round(units, 2) != units))
                    throw new InvalidOperationException(
                        "Attendance policy thresholds and conversion units support up to two decimal places.");

                if (p.CreatedAtUtc == default ||
                    !ValidAction(p.PublishedAtUtc, p.PublishedByUserId, p.CreatedAtUtc) ||
                    !ValidAction(p.RetiredAtUtc, p.RetiredByUserId,
                        p.PublishedAtUtc ?? p.CreatedAtUtc) ||
                    (p.RetiredAtUtc.HasValue && !p.PublishedAtUtc.HasValue))
                    throw new InvalidOperationException(
                        "Attendance policy publication or retirement history is invalid.");

                if (entry.State != EntityState.Modified)
                    continue;

                if (entry.Property(x => x.CreatedByUserId).IsModified ||
                    entry.Property(x => x.CreatedAtUtc).IsModified)
                    throw new InvalidOperationException(
                        "The original attendance policy creator cannot be changed.");

                if (entry.Property(x => x.RetiredAtUtc).OriginalValue.HasValue)
                    throw new InvalidOperationException(
                        "A retired attendance policy cannot be changed.");

                if (entry.Property(x => x.PublishedAtUtc).OriginalValue.HasValue)
                {
                    // Publishing fixes all policy rules; only retirement is permitted.
                    bool otherChanges = entry.Properties.Any(property =>
                        property.IsModified &&
                        property.Metadata.Name != nameof(AttendancePolicy.RetiredByUserId) &&
                        property.Metadata.Name != nameof(AttendancePolicy.RetiredAtUtc));

                    if (otherChanges || !p.RetiredAtUtc.HasValue)
                        throw new InvalidOperationException(
                            "A published attendance policy is immutable. Create a new version.");
                }
            }

            var policyChanges = ChangeTracker.Entries<ClassAttendancePolicyChange>().ToList();
            var verifiedPolicyChanges = new HashSet<ClassAttendancePolicyChange>();
            foreach (var change in policyChanges)
            {
                if (change.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException("Class attendance policy change history is append-only.");
                if (change.State == EntityState.Added)
                {
                    var h = change.Entity;
                    Validator.ValidateObject(h, new ValidationContext(h), true);
                    if (h.ClassOfferingId <= 0 || h.PreviousPolicyId <= 0 ||
                        h.NewPolicyId <= 0 || h.PreviousPolicyId == h.NewPolicyId ||
                        h.PreviousAssignedAtUtc == default || h.ChangedAtUtc <= h.PreviousAssignedAtUtc ||
                        string.IsNullOrWhiteSpace(h.Reason))
                        throw new InvalidOperationException("Invalid attendance policy change history.");
                }
            }

            foreach (var entry in ChangeTracker.Entries<ClassAttendancePolicy>())
            {
                if (entry.State == EntityState.Deleted)
                    throw new InvalidOperationException("The attendance policy assignment cannot be deleted.");

                if (entry.State is EntityState.Added or EntityState.Modified)
                {
                    Validator.ValidateObject(entry.Entity,
                        new ValidationContext(entry.Entity), true);
                    if (entry.Entity.AssignedAtUtc == default)
                        throw new InvalidOperationException("Policy assignment date is required.");
                }

                if (entry.State != EntityState.Modified) continue;
                var a = entry.Entity;
                var previousPolicy = entry.Property(x => x.AttendancePolicyId).OriginalValue;
                var previousActor = entry.Property(x => x.AssignedByUserId).OriginalValue;
                var previousAt = entry.Property(x => x.AssignedAtUtc).OriginalValue;
                var matches = policyChanges.Where(h => h.State == EntityState.Added &&
                    h.Entity.ClassOfferingId == a.ClassOfferingId).Select(h => h.Entity).ToList();

                if (!_authorizedAttendancePolicyChanges.Contains(a.ClassOfferingId) ||
                    entry.Property(x => x.ClassOfferingId).IsModified ||
                    previousPolicy == a.AttendancePolicyId || a.AssignedAtUtc <= previousAt ||
                    matches.Count != 1 || matches[0].PreviousPolicyId != previousPolicy ||
                    matches[0].NewPolicyId != a.AttendancePolicyId ||
                    matches[0].PreviousAssignedByUserId != previousActor ||
                    matches[0].PreviousAssignedAtUtc != previousAt ||
                    matches[0].ChangedByUserId != a.AssignedByUserId ||
                    matches[0].ChangedAtUtc != a.AssignedAtUtc)
                    throw new InvalidOperationException(
                        "Policy assignments require an authorized revision with matching history.");

                verifiedPolicyChanges.Add(matches[0]);
            }
            if (policyChanges.Any(h => h.State == EntityState.Added &&
                !verifiedPolicyChanges.Contains(h.Entity)))
                throw new InvalidOperationException("Policy change history requires an actual assignment revision.");

            foreach (var entry in ChangeTracker.Entries<AttendanceMeeting>())
            {
                var m = entry.Entity;

                if (entry.State == EntityState.Deleted)
                    throw new InvalidOperationException(
                        "Class meetings cannot be deleted. Cancel and replace them instead.");

                if (entry.State != EntityState.Added &&
                    entry.State != EntityState.Modified)
                    continue;

                Validator.ValidateObject(m, new ValidationContext(m), true);

                if (m.CreatedAtUtc == default ||
                    !ValidAction(m.UpdatedAtUtc, m.UpdatedByUserId, m.CreatedAtUtc) ||
                    !ValidAction(m.ConductedAtUtc, m.ConductedByUserId, m.CreatedAtUtc) ||
                    !ValidAction(m.CancelledAtUtc, m.CancelledByUserId, m.CreatedAtUtc) ||
                    (m.Status == AttendanceMeetingStatus.Conducted) != m.ConductedAtUtc.HasValue ||
                    (m.Status == AttendanceMeetingStatus.Cancelled) != m.CancelledAtUtc.HasValue ||
                    (m.Status != AttendanceMeetingStatus.Cancelled && m.CancellationReason is not null))
                    throw new InvalidOperationException(
                        "The attendance meeting status and actor information do not agree.");

                if (entry.State != EntityState.Modified)
                    continue;

                if (entry.Property(x => x.Status).OriginalValue != AttendanceMeetingStatus.Scheduled)
                    throw new InvalidOperationException(
                        "A conducted or cancelled class meeting cannot be directly modified.");

                if (entry.Property(x => x.ClassOfferingId).IsModified ||
                    entry.Property(x => x.MeetingDate).IsModified ||
                    entry.Property(x => x.StartTime).IsModified ||
                    entry.Property(x => x.EndTime).IsModified ||
                    entry.Property(x => x.ReplacesMeetingId).IsModified ||
                    entry.Property(x => x.CreatedByUserId).IsModified ||
                    entry.Property(x => x.CreatedAtUtc).IsModified)
                    throw new InvalidOperationException(
                        "To reschedule a class meeting, cancel it and register a replacement.");

                if (!m.UpdatedAtUtc.HasValue ||
                    m.UpdatedAtUtc.Value <= (entry.Property(x => x.UpdatedAtUtc).OriginalValue
                        ?? m.CreatedAtUtc))
                    throw new InvalidOperationException(
                        "Meeting changes require a new modification time and actor.");
            }

            var histories = ChangeTracker.Entries<AttendanceCorrectionHistory>().ToList();

            foreach (var entry in histories)
            {
                if (entry.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException(
                        "Attendance correction history is append-only.");

                if (entry.State == EntityState.Added)
                {
                    Validator.ValidateObject(entry.Entity,
                        new ValidationContext(entry.Entity), true);

                    if (entry.Entity.ChangedAtUtc == default)
                        throw new InvalidOperationException("Correction time is required.");
                }
            }

            // Each actual correction must have exactly one matching audit entry
            // saved atomically with the attendance update.
            var verifiedCorrections = new HashSet<AttendanceCorrectionHistory>();

            foreach (var entry in ChangeTracker.Entries<AttendanceRecord>())
            {
                var r = entry.Entity;

                if (entry.State == EntityState.Deleted)
                    throw new InvalidOperationException(
                        "Attendance records cannot be deleted. Record a justified reset.");

                if (entry.State != EntityState.Added &&
                    entry.State != EntityState.Modified)
                    continue;

                Validator.ValidateObject(r, new ValidationContext(r), true);

                if (r.RecordedAtUtc == default ||
                    !ValidAction(r.UpdatedAtUtc, r.UpdatedByUserId, r.RecordedAtUtc))
                    throw new InvalidOperationException(
                        "Attendance encoding actor or timestamp is invalid.");

                if (entry.State == EntityState.Added)
                {
                    if (r.Status == AttendanceStatus.NotRecorded ||
                        r.UpdatedAtUtc.HasValue)
                        throw new InvalidOperationException(
                            "A new record must represent a valid encoded attendance status.");

                    continue;
                }

                if (entry.Property(x => x.ClassOfferingId).IsModified ||
                    entry.Property(x => x.AttendanceMeetingId).IsModified ||
                    entry.Property(x => x.EnrollmentId).IsModified ||
                    entry.Property(x => x.RecordedByUserId).IsModified ||
                    entry.Property(x => x.RecordedAtUtc).IsModified)
                    throw new InvalidOperationException(
                        "Original attendance record identity and encoding information are immutable.");

                var priorStatus = entry.Property(x => x.Status).OriginalValue;
                var priorRemarks = entry.Property(x => x.Remarks).OriginalValue;
                var priorUpdate = entry.Property(x => x.UpdatedAtUtc).OriginalValue
                    ?? r.RecordedAtUtc;

                if (priorStatus == r.Status && priorRemarks == r.Remarks)
                    throw new InvalidOperationException(
                        "No attendance status or remarks change was provided.");

                if (!r.UpdatedAtUtc.HasValue || r.UpdatedAtUtc.Value <= priorUpdate)
                    throw new InvalidOperationException(
                        "Corrections require a new modification time and actor.");

                var matching = histories
                    .Where(h => h.State == EntityState.Added &&
                        h.Entity.AttendanceRecordId == r.Id)
                    .Select(h => h.Entity)
                    .ToList();

                if (matching.Count != 1 ||
                    matching[0].PreviousStatus != priorStatus ||
                    matching[0].NewStatus != r.Status ||
                    matching[0].PreviousRemarks != priorRemarks ||
                    matching[0].NewRemarks != r.Remarks ||
                    matching[0].ChangedByUserId != r.UpdatedByUserId ||
                    matching[0].ChangedAtUtc != r.UpdatedAtUtc.Value)
                    throw new InvalidOperationException(
                        "Every attendance correction must include its matching correction history.");

                verifiedCorrections.Add(matching[0]);
            }

            if (histories.Any(h => h.State == EntityState.Added &&
                !verifiedCorrections.Contains(h.Entity)))
                throw new InvalidOperationException(
                    "An attendance correction history must accompany an actual attendance update.");
        }

        private readonly HashSet<StudentAcademicTermSnapshot> _authorizedAcademicTerms = new();
        private readonly HashSet<StudentAcademicConsultation> _authorizedAcademicConsultations = new();

        internal void AuthorizeAcademicTermSnapshot(StudentAcademicTermSnapshot row) => _authorizedAcademicTerms.Add(row);
        internal void AuthorizeAcademicConsultation(StudentAcademicConsultation row) => _authorizedAcademicConsultations.Add(row);

        private void ProtectAcademicRetentionHistory()
        {
            foreach (var entry in ChangeTracker.Entries<StudentAcademicTermSnapshot>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (Database.CurrentTransaction is null || !_authorizedAcademicTerms.Remove(entry.Entity))
                        throw new InvalidOperationException("Use the authorized registrar-confirmed term review workflow.");
                    AcademicRetentionRules.Validate(entry.Entity, AcademicRiskRules.PhilippineDate(DateTimeOffset.UtcNow));
                }
                else if (entry.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException("Academic term history is append-only. Record a justified revision or withdrawal.");
            }
            foreach (var entry in ChangeTracker.Entries<StudentAcademicConsultation>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (Database.CurrentTransaction is null || !_authorizedAcademicConsultations.Remove(entry.Entity))
                        throw new InvalidOperationException("Use the authorized class consultation workflow.");
                }
                else if (entry.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException("Consultation history is append-only. Record a follow-up instead.");
            }
        }

        private readonly HashSet<StudentResidencySnapshot> _authorizedResidencySnapshots = new();

        internal void AuthorizeResidencySnapshot(StudentResidencySnapshot row) =>
            _authorizedResidencySnapshots.Add(row);

        private void ProtectResidencyHistory()
        {
            foreach (var entry in ChangeTracker.Entries<StudentResidencySnapshot>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (Database.CurrentTransaction is null || !_authorizedResidencySnapshots.Remove(entry.Entity))
                        throw new InvalidOperationException("Use the authorized administrator residency review workflow.");
                    AcademicRiskRules.ValidateSnapshot(entry.Entity,
                        AcademicRiskRules.PhilippineDate(DateTimeOffset.UtcNow));
                }
                else if (entry.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException("Residency history is append-only. Record a justified revision or withdrawal.");
            }
        }

        private readonly HashSet<ParticipationOpportunityEvent> _authorizedParticipationEvents = new();

        internal void AuthorizeParticipationEvent(ParticipationOpportunityEvent opportunity) =>
            _authorizedParticipationEvents.Add(opportunity);

        private void ProtectParticipationHistory()
        {
            static bool Changed(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry, string propertyName)
            {
                var property = entry.Property(propertyName);
                return property.IsModified && !object.Equals(property.OriginalValue, property.CurrentValue);
            }

            foreach (var entry in ChangeTracker.Entries<ParticipationOpportunityEvent>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (Database.CurrentTransaction is null || !_authorizedParticipationEvents.Remove(entry.Entity))
                        throw new InvalidOperationException("Use the authorized teacher participation tracker.");
                    ParticipationMonitoringRules.ValidateSnapshot(entry.Entity);
                }
                else if (entry.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException("Participation opportunity history is append-only. Record a justified correction.");
            }

            // Records collected against the roster belong to that enrollment.
            // A first claim is still permitted, but a claimed identity cannot
            // be reassigned or unlinked once participation evidence exists.
            foreach (var entry in ChangeTracker.Entries<Enrollment>())
            {
                if (entry.State is not (EntityState.Modified or EntityState.Deleted))
                    continue;
                if (!ParticipationOpportunityEvents.Any(e => e.EnrollmentId == entry.Entity.EnrollmentId))
                    continue;
                if (entry.State == EntityState.Deleted ||
                    Changed(entry, nameof(Enrollment.ClassOfferingId)) ||
                    Changed(entry, nameof(Enrollment.StudentNo)) ||
                    Changed(entry, nameof(Enrollment.StudentName)) ||
                    (Changed(entry, nameof(Enrollment.StudentUserId)) &&
                        !string.IsNullOrWhiteSpace(entry.Property(x => x.StudentUserId).OriginalValue)))
                    throw new InvalidOperationException("An enrollment with participation records cannot be removed, reassigned or unlinked.");
            }
        }

        private static bool ValidAction(DateTime? atUtc, string? userId, DateTime earliest)
        {
            return atUtc.HasValue
                ? !string.IsNullOrWhiteSpace(userId) && atUtc.Value >= earliest
                : userId is null;
        }


        // ==================================================
        // SYNCHRONOUS SAVE
        // ==================================================

        public override int SaveChanges(
            bool acceptAllChangesOnSuccess)
        {
            NormalizeCodes();

            ProtectAssessmentEvidence();
            ProtectGradingConfigurationHistory();
            ProtectDepartmentHeadAssignmentHistory();
            ProtectCollegeSecretaryAssignmentHistory();
            ProtectAttendanceHistory();
            ProtectFacultyMeetingReports();
            ProtectParticipationHistory();
            ProtectResidencyHistory();
            ProtectAcademicRetentionHistory();

            return base.SaveChanges(
                acceptAllChangesOnSuccess);
        }


        // ==================================================
        // ASYNCHRONOUS SAVE
        // ==================================================

        public override Task<int> SaveChangesAsync(
            bool acceptAllChangesOnSuccess,
            CancellationToken cancellationToken = default)
        {
            NormalizeCodes();

            ProtectAssessmentEvidence();
            ProtectGradingConfigurationHistory();
            ProtectDepartmentHeadAssignmentHistory();
            ProtectCollegeSecretaryAssignmentHistory();
            ProtectAttendanceHistory();
            ProtectFacultyMeetingReports();
            ProtectParticipationHistory();
            ProtectResidencyHistory();
            ProtectAcademicRetentionHistory();

            return base.SaveChangesAsync(
                acceptAllChangesOnSuccess,
                cancellationToken);
        }
    }
}

#pragma warning restore IDE0290
