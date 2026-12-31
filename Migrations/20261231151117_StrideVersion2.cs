using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GradeProgressMonitoring.Migrations
{
    /// <inheritdoc />
    public partial class StrideVersion2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ClassOfferings_SubjectCode_Term_SchoolYear_CourseYearSectio~",
                table: "ClassOfferings");

            migrationBuilder.AddColumn<string>(
                name: "AdminRemarks",
                table: "SubjectCatalogs",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ApprovalStatus",
                table: "SubjectCatalogs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CurriculumVersionId",
                table: "SubjectCatalogs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DepartmentId",
                table: "SubjectCatalogs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedSubjectCode",
                table: "SubjectCatalogs",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "PreviousSubjectVersionId",
                table: "SubjectCatalogs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAtUtc",
                table: "SubjectCatalogs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewedByUserId",
                table: "SubjectCatalogs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Semester",
                table: "SubjectCatalogs",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedAtUtc",
                table: "SubjectCatalogs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubmittedByUserId",
                table: "SubjectCatalogs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SupportingReference",
                table: "SubjectCatalogs",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TeacherRemarks",
                table: "SubjectCatalogs",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ActivityRecordedAtUtc",
                table: "ComponentItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ActivityRecordedByUserId",
                table: "ComponentItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ActivityRemarks",
                table: "ComponentItems",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ActivityTitle",
                table: "ComponentItems",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsMaxScoreConfirmed",
                table: "ComponentItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "ComponentItems",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "MaxScoreConfirmedAtUtc",
                table: "ComponentItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MaxScoreConfirmedByUserId",
                table: "ComponentItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Period",
                table: "ComponentItems",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SubmissionDeadlineHistoryJson",
                table: "ComponentItems",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WeeklyStatus",
                table: "ComponentItems",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SubjectCatalogId",
                table: "ClassOfferings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TeacherProfileId",
                table: "ClassOfferings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Enrollments_EnrollmentId_ClassOfferingId",
                table: "Enrollments",
                columns: new[] { "EnrollmentId", "ClassOfferingId" });

            migrationBuilder.CreateTable(
                name: "AttendancePolicies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    PolicyReference = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CountingBasis = table.Column<int>(type: "integer", nullable: false),
                    CountingMethod = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    ThresholdUnit = table.Column<int>(type: "integer", nullable: false),
                    AbsenceWarningThreshold = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    AbsenceDropReviewThreshold = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    DropReviewWhenExceeded = table.Column<bool>(type: "boolean", nullable: false),
                    LateArrivalsPerAbsence = table.Column<int>(type: "integer", nullable: true),
                    AbsenceUnitsPerLateGroup = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    LateWarningThreshold = table.Column<int>(type: "integer", nullable: true),
                    LateDropReviewThreshold = table.Column<int>(type: "integer", nullable: true),
                    ExcusedAbsences = table.Column<int>(type: "integer", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "text", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PublishedByUserId = table.Column<string>(type: "text", nullable: true),
                    PublishedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RetiredByUserId = table.Column<string>(type: "text", nullable: true),
                    RetiredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendancePolicies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AttendancePolicies_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendancePolicies_AspNetUsers_PublishedByUserId",
                        column: x => x.PublishedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendancePolicies_AspNetUsers_RetiredByUserId",
                        column: x => x.RetiredByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Colleges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Colleges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StudentAcademicConsultations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClassOfferingId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: false),
                    RecordedByUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    OccurredOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Action = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    FollowUp = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentAcademicConsultations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentAcademicConsultations_AspNetUsers_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentAcademicConsultations_Enrollments_EnrollmentId_Class~",
                        columns: x => new { x.EnrollmentId, x.ClassOfferingId },
                        principalTable: "Enrollments",
                        principalColumns: new[] { "EnrollmentId", "ClassOfferingId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StudentAcademicTermSnapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StudentUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    StudentNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SchoolYearStart = table.Column<int>(type: "integer", nullable: false),
                    Term = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    EnrolledUnits100 = table.Column<int>(type: "integer", nullable: false),
                    FailedUnits100 = table.Column<int>(type: "integer", nullable: true),
                    FailedSubjects = table.Column<int>(type: "integer", nullable: true),
                    OfficiallyDroppedSubjects = table.Column<int>(type: "integer", nullable: true),
                    StatusDuringTerm = table.Column<int>(type: "integer", nullable: false),
                    ConfirmedOutcome = table.Column<int>(type: "integer", nullable: false),
                    PriorWarning = table.Column<int>(type: "integer", nullable: false),
                    PriorProbation = table.Column<int>(type: "integer", nullable: false),
                    VerifiedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    RegistrarReference = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ChangeReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Withdrawn = table.Column<bool>(type: "boolean", nullable: false),
                    RecordedByUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentAcademicTermSnapshots", x => x.Id);
                    table.CheckConstraint("CK_AcademicTerm_Revision", "\"Revision\" > 0 AND ((\"Revision\" = 1 AND \"ChangeReason\" IS NULL AND NOT \"Withdrawn\") OR (\"Revision\" > 1 AND \"ChangeReason\" IS NOT NULL))");
                    table.CheckConstraint("CK_AcademicTerm_Status", "\"StatusDuringTerm\" BETWEEN 0 AND 4 AND \"ConfirmedOutcome\" BETWEEN 0 AND 4 AND \"PriorWarning\" BETWEEN 0 AND 2 AND \"PriorProbation\" BETWEEN 0 AND 2");
                    table.CheckConstraint("CK_AcademicTerm_Units", "\"EnrolledUnits100\" BETWEEN 1 AND 10000 AND ((\"FailedUnits100\" IS NULL AND \"FailedSubjects\" IS NULL) OR (\"FailedUnits100\" IS NOT NULL AND \"FailedSubjects\" IS NOT NULL AND \"FailedUnits100\" BETWEEN 0 AND \"EnrolledUnits100\" AND \"FailedSubjects\" BETWEEN 0 AND 100 AND (\"FailedUnits100\" = 0 OR \"FailedSubjects\" > 0)))");
                    table.ForeignKey(
                        name: "FK_StudentAcademicTermSnapshots_AspNetUsers_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentAcademicTermSnapshots_AspNetUsers_StudentUserId",
                        column: x => x.StudentUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StudentResidencySnapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StudentUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    StudentNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Program = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    MaximumYears = table.Column<int>(type: "integer", nullable: false),
                    FirstAdmissionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LastEligibleDate = table.Column<DateOnly>(type: "date", nullable: false),
                    VerifiedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    RegistrarReference = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ChangeReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Withdrawn = table.Column<bool>(type: "boolean", nullable: false),
                    RecordedByUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentResidencySnapshots", x => x.Id);
                    table.CheckConstraint("CK_StudentResidencySnapshots_Dates", "\"FirstAdmissionDate\" < \"LastEligibleDate\" AND \"FirstAdmissionDate\" <= \"VerifiedOn\"");
                    table.CheckConstraint("CK_StudentResidencySnapshots_MaximumYears", "\"MaximumYears\" BETWEEN 1 AND 50");
                    table.CheckConstraint("CK_StudentResidencySnapshots_Revision", "\"Revision\" > 0 AND ((\"Revision\" = 1 AND \"ChangeReason\" IS NULL AND NOT \"Withdrawn\") OR (\"Revision\" > 1 AND \"ChangeReason\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_StudentResidencySnapshots_AspNetUsers_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentResidencySnapshots_AspNetUsers_StudentUserId",
                        column: x => x.StudentUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubjectReviewHistories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SubjectCatalogId = table.Column<int>(type: "integer", nullable: false),
                    ActorUserId = table.Column<string>(type: "text", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    PreviousStatus = table.Column<int>(type: "integer", nullable: true),
                    NewStatus = table.Column<int>(type: "integer", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SubjectSnapshotJson = table.Column<string>(type: "text", nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubjectReviewHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SubjectReviewHistories_AspNetUsers_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubjectReviewHistories_SubjectCatalogs_SubjectCatalogId",
                        column: x => x.SubjectCatalogId,
                        principalTable: "SubjectCatalogs",
                        principalColumn: "SubjectCatalogId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClassAttendancePolicies",
                columns: table => new
                {
                    ClassOfferingId = table.Column<int>(type: "integer", nullable: false),
                    AttendancePolicyId = table.Column<int>(type: "integer", nullable: false),
                    AssignedByUserId = table.Column<string>(type: "text", nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassAttendancePolicies", x => x.ClassOfferingId);
                    table.ForeignKey(
                        name: "FK_ClassAttendancePolicies_AspNetUsers_AssignedByUserId",
                        column: x => x.AssignedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendancePolicies_AttendancePolicies_AttendancePolicy~",
                        column: x => x.AttendancePolicyId,
                        principalTable: "AttendancePolicies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendancePolicies_ClassOfferings_ClassOfferingId",
                        column: x => x.ClassOfferingId,
                        principalTable: "ClassOfferings",
                        principalColumn: "ClassOfferingId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CollegeSecretaryAssignments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CollegeId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    AssignedByUserId = table.Column<string>(type: "text", nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedByUserId = table.Column<string>(type: "text", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CollegeSecretaryAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CollegeSecretaryAssignments_AspNetUsers_AssignedByUserId",
                        column: x => x.AssignedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CollegeSecretaryAssignments_AspNetUsers_EndedByUserId",
                        column: x => x.EndedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CollegeSecretaryAssignments_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CollegeSecretaryAssignments_Colleges_CollegeId",
                        column: x => x.CollegeId,
                        principalTable: "Colleges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Departments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CollegeId = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Departments_Colleges_CollegeId",
                        column: x => x.CollegeId,
                        principalTable: "Colleges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceMeetings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClassOfferingId = table.Column<int>(type: "integer", nullable: false),
                    MeetingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReplacesMeetingId = table.Column<int>(type: "integer", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "text", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "text", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConductedByUserId = table.Column<string>(type: "text", nullable: true),
                    ConductedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledByUserId = table.Column<string>(type: "text", nullable: true),
                    CancelledAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancellationReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceMeetings", x => x.Id);
                    table.UniqueConstraint("AK_AttendanceMeetings_Id_ClassOfferingId", x => new { x.Id, x.ClassOfferingId });
                    table.CheckConstraint("CK_AttendanceMeetings_Status", "\"Status\" IN (0, 1, 2)");
                    table.CheckConstraint("CK_AttendanceMeetings_Time", "\"EndTime\" > \"StartTime\"");
                    table.ForeignKey(
                        name: "FK_AttendanceMeetings_AspNetUsers_CancelledByUserId",
                        column: x => x.CancelledByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceMeetings_AspNetUsers_ConductedByUserId",
                        column: x => x.ConductedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceMeetings_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceMeetings_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceMeetings_AttendanceMeetings_ReplacesMeetingId_Cla~",
                        columns: x => new { x.ReplacesMeetingId, x.ClassOfferingId },
                        principalTable: "AttendanceMeetings",
                        principalColumns: new[] { "Id", "ClassOfferingId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceMeetings_ClassAttendancePolicies_ClassOfferingId",
                        column: x => x.ClassOfferingId,
                        principalTable: "ClassAttendancePolicies",
                        principalColumn: "ClassOfferingId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceMeetings_ClassOfferings_ClassOfferingId",
                        column: x => x.ClassOfferingId,
                        principalTable: "ClassOfferings",
                        principalColumn: "ClassOfferingId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClassAttendancePolicyChanges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClassOfferingId = table.Column<int>(type: "integer", nullable: false),
                    PreviousPolicyId = table.Column<int>(type: "integer", nullable: false),
                    NewPolicyId = table.Column<int>(type: "integer", nullable: false),
                    PreviousAssignedByUserId = table.Column<string>(type: "text", nullable: false),
                    PreviousAssignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ChangedByUserId = table.Column<string>(type: "text", nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassAttendancePolicyChanges", x => x.Id);
                    table.CheckConstraint("CK_ClassAttendancePolicyChanges_DifferentPolicy", "\"PreviousPolicyId\" <> \"NewPolicyId\"");
                    table.ForeignKey(
                        name: "FK_ClassAttendancePolicyChanges_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendancePolicyChanges_AspNetUsers_PreviousAssignedBy~",
                        column: x => x.PreviousAssignedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendancePolicyChanges_AttendancePolicies_NewPolicyId",
                        column: x => x.NewPolicyId,
                        principalTable: "AttendancePolicies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendancePolicyChanges_AttendancePolicies_PreviousPol~",
                        column: x => x.PreviousPolicyId,
                        principalTable: "AttendancePolicies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendancePolicyChanges_ClassAttendancePolicies_ClassO~",
                        column: x => x.ClassOfferingId,
                        principalTable: "ClassAttendancePolicies",
                        principalColumn: "ClassOfferingId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AcademicPrograms",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DepartmentId = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademicPrograms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademicPrograms_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DepartmentHeadAssignments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    DepartmentId = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    AssignedByUserId = table.Column<string>(type: "text", nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedByUserId = table.Column<string>(type: "text", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DepartmentHeadAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DepartmentHeadAssignments_AspNetUsers_AssignedByUserId",
                        column: x => x.AssignedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DepartmentHeadAssignments_AspNetUsers_EndedByUserId",
                        column: x => x.EndedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DepartmentHeadAssignments_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DepartmentHeadAssignments_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GradingConfigurationRevisions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClassOfferingId = table.Column<int>(type: "integer", nullable: false),
                    DepartmentId = table.Column<int>(type: "integer", nullable: false),
                    RevisionNumber = table.Column<int>(type: "integer", nullable: false),
                    PreviousRevisionId = table.Column<int>(type: "integer", nullable: true),
                    ConfigurationJson = table.Column<string>(type: "text", nullable: false),
                    OpenAllItemsForEncoding = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ChangeJustification = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    CreatedByUserId = table.Column<string>(type: "text", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SubmittedByUserId = table.Column<string>(type: "text", nullable: true),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReviewedByUserId = table.Column<string>(type: "text", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReviewRemarks = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ResponsibilityAcknowledged = table.Column<bool>(type: "boolean", nullable: false),
                    ResponsibilityStatement = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    PresentedByUserId = table.Column<string>(type: "text", nullable: true),
                    PresentedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PresentationRecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PresentationRemarks = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ActivatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LockedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SupersededAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradingConfigurationRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradingConfigurationRevisions_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradingConfigurationRevisions_AspNetUsers_PresentedByUserId",
                        column: x => x.PresentedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradingConfigurationRevisions_AspNetUsers_ReviewedByUserId",
                        column: x => x.ReviewedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradingConfigurationRevisions_AspNetUsers_SubmittedByUserId",
                        column: x => x.SubmittedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradingConfigurationRevisions_ClassOfferings_ClassOfferingId",
                        column: x => x.ClassOfferingId,
                        principalTable: "ClassOfferings",
                        principalColumn: "ClassOfferingId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradingConfigurationRevisions_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradingConfigurationRevisions_GradingConfigurationRevisions~",
                        column: x => x.PreviousRevisionId,
                        principalTable: "GradingConfigurationRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TeacherProfiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FullName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    DepartmentId = table.Column<int>(type: "integer", nullable: false),
                    ApprovalStatus = table.Column<int>(type: "integer", nullable: false),
                    RegisteredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ApprovedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FacultyPosition = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeacherProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeacherProfiles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeacherProfiles_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceRecords",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClassOfferingId = table.Column<int>(type: "integer", nullable: false),
                    AttendanceMeetingId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RecordedByUserId = table.Column<string>(type: "text", nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "text", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceRecords", x => x.Id);
                    table.CheckConstraint("CK_AttendanceRecords_Status", "\"Status\" IN (0, 1, 2, 3, 4)");
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_AspNetUsers_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_AttendanceMeetings_AttendanceMeetingId_Cl~",
                        columns: x => new { x.AttendanceMeetingId, x.ClassOfferingId },
                        principalTable: "AttendanceMeetings",
                        principalColumns: new[] { "Id", "ClassOfferingId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceRecords_Enrollments_EnrollmentId_ClassOfferingId",
                        columns: x => new { x.EnrollmentId, x.ClassOfferingId },
                        principalTable: "Enrollments",
                        principalColumns: new[] { "EnrollmentId", "ClassOfferingId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FacultyMeetingReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AttendanceMeetingId = table.Column<int>(type: "integer", nullable: false),
                    ClassOfferingId = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    Mode = table.Column<int>(type: "integer", nullable: false),
                    Accomplishment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RecordedByUserId = table.Column<string>(type: "text", nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacultyMeetingReports", x => x.Id);
                    table.CheckConstraint("CK_FacultyMeetingReports_Mode", "\"Mode\" IN (1,2)");
                    table.CheckConstraint("CK_FacultyMeetingReports_Revision", "\"Revision\" > 0");
                    table.ForeignKey(
                        name: "FK_FacultyMeetingReports_AspNetUsers_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FacultyMeetingReports_AttendanceMeetings_AttendanceMeetingI~",
                        columns: x => new { x.AttendanceMeetingId, x.ClassOfferingId },
                        principalTable: "AttendanceMeetings",
                        principalColumns: new[] { "Id", "ClassOfferingId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ParticipationOpportunityEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OpportunityKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    ClassOfferingId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: false),
                    AttendanceMeetingId = table.Column<int>(type: "integer", nullable: false),
                    Method = table.Column<int>(type: "integer", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    Topic = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    StudentFeedback = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ChangeReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedByUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParticipationOpportunityEvents", x => x.Id);
                    table.CheckConstraint("CK_ParticipationOpportunityEvents_Method", "\"Method\" IN (1,2,3,4,5,6,7)");
                    table.CheckConstraint("CK_ParticipationOpportunityEvents_Outcome", "\"Outcome\" IN (1,2,3,4,5)");
                    table.CheckConstraint("CK_ParticipationOpportunityEvents_Revision", "\"Revision\" > 0 AND ((\"Revision\" = 1 AND \"ChangeReason\" IS NULL AND \"Outcome\" <> 5) OR (\"Revision\" > 1 AND \"ChangeReason\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_ParticipationOpportunityEvents_AspNetUsers_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ParticipationOpportunityEvents_AttendanceMeetings_Attendanc~",
                        columns: x => new { x.AttendanceMeetingId, x.ClassOfferingId },
                        principalTable: "AttendanceMeetings",
                        principalColumns: new[] { "Id", "ClassOfferingId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ParticipationOpportunityEvents_Enrollments_EnrollmentId_Cla~",
                        columns: x => new { x.EnrollmentId, x.ClassOfferingId },
                        principalTable: "Enrollments",
                        principalColumns: new[] { "EnrollmentId", "ClassOfferingId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CurriculumVersions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AcademicProgramId = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    EffectiveSchoolYear = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CurriculumVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CurriculumVersions_AcademicPrograms_AcademicProgramId",
                        column: x => x.AcademicProgramId,
                        principalTable: "AcademicPrograms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssessmentScoreRecords",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ClassOfferingId = table.Column<int>(type: "integer", nullable: false),
                    EnrollmentId = table.Column<int>(type: "integer", nullable: false),
                    ComponentItemId = table.Column<int>(type: "integer", nullable: false),
                    GradingConfigurationRevisionId = table.Column<int>(type: "integer", nullable: false),
                    MaximumScore = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    DirectScore = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    RubricScoresJson = table.Column<string>(type: "text", nullable: true),
                    EffectiveDeadlineUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EarnedPoints = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    DaysLate = table.Column<int>(type: "integer", nullable: false),
                    DeductionPoints = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Forfeited = table.Column<bool>(type: "boolean", nullable: false),
                    FinalRawScore = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    EncodedByUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    EncodedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssessmentScoreRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssessmentScoreRecords_AspNetUsers_EncodedByUserId",
                        column: x => x.EncodedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssessmentScoreRecords_ComponentItems_ComponentItemId",
                        column: x => x.ComponentItemId,
                        principalTable: "ComponentItems",
                        principalColumn: "ComponentItemId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssessmentScoreRecords_Enrollments_EnrollmentId_ClassOfferi~",
                        columns: x => new { x.EnrollmentId, x.ClassOfferingId },
                        principalTable: "Enrollments",
                        principalColumns: new[] { "EnrollmentId", "ClassOfferingId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssessmentScoreRecords_GradingConfigurationRevisions_Gradin~",
                        column: x => x.GradingConfigurationRevisionId,
                        principalTable: "GradingConfigurationRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FacultyDevelopmentPlans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TeacherProfileId = table.Column<int>(type: "integer", nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    DataJson = table.Column<string>(type: "text", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacultyDevelopmentPlans", x => x.Id);
                    table.CheckConstraint("CK_FacultyDevelopmentPlans_Revision", "\"Revision\" > 0");
                    table.ForeignKey(
                        name: "FK_FacultyDevelopmentPlans_TeacherProfiles_TeacherProfileId",
                        column: x => x.TeacherProfileId,
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FacultyPerformancePlans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TeacherProfileId = table.Column<int>(type: "integer", nullable: false),
                    ReportingYear = table.Column<int>(type: "integer", nullable: false),
                    Half = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    CatalogVersion = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TargetsJson = table.Column<string>(type: "text", nullable: false),
                    ProposedRaterName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    ProposedRaterPosition = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacultyPerformancePlans", x => x.Id);
                    table.CheckConstraint("CK_FacultyPerformancePlans_Half", "\"Half\" IN (1, 2)");
                    table.CheckConstraint("CK_FacultyPerformancePlans_Revision", "\"Revision\" > 0");
                    table.CheckConstraint("CK_FacultyPerformancePlans_Year", "\"ReportingYear\" BETWEEN 2000 AND 2099");
                    table.ForeignKey(
                        name: "FK_FacultyPerformancePlans_TeacherProfiles_TeacherProfileId",
                        column: x => x.TeacherProfileId,
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FacultyPerformanceReviews",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TeacherProfileId = table.Column<int>(type: "integer", nullable: false),
                    ReportingYear = table.Column<int>(type: "integer", nullable: false),
                    Half = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    DataJson = table.Column<string>(type: "text", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacultyPerformanceReviews", x => x.Id);
                    table.CheckConstraint("CK_FacultyPerformanceReviews_Half", "\"Half\" IN (1, 2)");
                    table.CheckConstraint("CK_FacultyPerformanceReviews_Revision", "\"Revision\" > 0");
                    table.CheckConstraint("CK_FacultyPerformanceReviews_Year", "\"ReportingYear\" BETWEEN 2000 AND 2099");
                    table.ForeignKey(
                        name: "FK_FacultyPerformanceReviews_TeacherProfiles_TeacherProfileId",
                        column: x => x.TeacherProfileId,
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FacultyTrainingProviders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Website = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: false),
                    Specializations = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SuggestedByTeacherProfileId = table.Column<int>(type: "integer", nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacultyTrainingProviders", x => x.Id);
                    table.CheckConstraint("CK_FacultyTrainingProviders_Revision", "\"Revision\" > 0");
                    table.ForeignKey(
                        name: "FK_FacultyTrainingProviders_TeacherProfiles_SuggestedByTeacher~",
                        column: x => x.SuggestedByTeacherProfileId,
                        principalTable: "TeacherProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AttendanceCorrectionHistories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AttendanceRecordId = table.Column<int>(type: "integer", nullable: false),
                    PreviousStatus = table.Column<int>(type: "integer", nullable: false),
                    NewStatus = table.Column<int>(type: "integer", nullable: false),
                    PreviousRemarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    NewRemarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ChangeReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ChangedByUserId = table.Column<string>(type: "text", nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceCorrectionHistories", x => x.Id);
                    table.CheckConstraint("CK_AttendanceCorrectionHistories_Status", "\"PreviousStatus\" IN (0, 1, 2, 3, 4) AND \"NewStatus\" IN (0, 1, 2, 3, 4)");
                    table.ForeignKey(
                        name: "FK_AttendanceCorrectionHistories_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AttendanceCorrectionHistories_AttendanceRecords_AttendanceR~",
                        column: x => x.AttendanceRecordId,
                        principalTable: "AttendanceRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AssessmentScoreCorrections",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AssessmentScoreRecordId = table.Column<int>(type: "integer", nullable: false),
                    CorrectionNumber = table.Column<int>(type: "integer", nullable: false),
                    DirectScore = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    RubricScoresJson = table.Column<string>(type: "text", nullable: true),
                    SubmittedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EarnedPoints = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    DaysLate = table.Column<int>(type: "integer", nullable: false),
                    DeductionPoints = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Forfeited = table.Column<bool>(type: "boolean", nullable: false),
                    FinalRawScore = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CorrectedByUserId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    CorrectedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssessmentScoreCorrections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssessmentScoreCorrections_AspNetUsers_CorrectedByUserId",
                        column: x => x.CorrectedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AssessmentScoreCorrections_AssessmentScoreRecords_Assessmen~",
                        column: x => x.AssessmentScoreRecordId,
                        principalTable: "AssessmentScoreRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FacultyTrainingOpportunities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProviderId = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    Tags = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: false),
                    Delivery = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Location = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    CostNote = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CertificateNote = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    CpdNote = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RegistrationDeadline = table.Column<DateOnly>(type: "date", nullable: true),
                    SourceUrl = table.Column<string>(type: "character varying(800)", maxLength: 800, nullable: false),
                    IsPublished = table.Column<bool>(type: "boolean", nullable: false),
                    VerifiedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FacultyTrainingOpportunities", x => x.Id);
                    table.CheckConstraint("CK_FacultyTrainingOpportunities_Revision", "\"Revision\" > 0");
                    table.ForeignKey(
                        name: "FK_FacultyTrainingOpportunities_FacultyTrainingProviders_Provi~",
                        column: x => x.ProviderId,
                        principalTable: "FacultyTrainingProviders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SubjectCatalogs_DepartmentId",
                table: "SubjectCatalogs",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_SubjectCatalogs_PreviousSubjectVersionId",
                table: "SubjectCatalogs",
                column: "PreviousSubjectVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_SubjectCatalogs_ReviewedByUserId",
                table: "SubjectCatalogs",
                column: "ReviewedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SubjectCatalogs_SubmittedByUserId",
                table: "SubjectCatalogs",
                column: "SubmittedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_SubjectCatalog_Curriculum_Code",
                table: "SubjectCatalogs",
                columns: new[] { "CurriculumVersionId", "NormalizedSubjectCode" },
                unique: true,
                filter: "\"CurriculumVersionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_ClassOfferings_Teacher_Catalog",
                table: "ClassOfferings",
                columns: new[] { "TeacherProfileId", "SubjectCatalogId", "Term", "SchoolYear", "CourseYearSection", "ClassType" },
                unique: true,
                filter: "\"TeacherProfileId\" IS NOT NULL AND \"SubjectCatalogId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_ClassOfferings_Teacher_Legacy",
                table: "ClassOfferings",
                columns: new[] { "TeacherProfileId", "SubjectCode", "Term", "SchoolYear", "CourseYearSection", "ClassType" },
                unique: true,
                filter: "\"TeacherProfileId\" IS NOT NULL AND \"SubjectCatalogId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_ClassOfferings_Unassigned_Catalog",
                table: "ClassOfferings",
                columns: new[] { "SubjectCatalogId", "Term", "SchoolYear", "CourseYearSection", "ClassType" },
                unique: true,
                filter: "\"TeacherProfileId\" IS NULL AND \"SubjectCatalogId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_ClassOfferings_Unassigned_Legacy",
                table: "ClassOfferings",
                columns: new[] { "SubjectCode", "Term", "SchoolYear", "CourseYearSection", "ClassType" },
                unique: true,
                filter: "\"TeacherProfileId\" IS NULL AND \"SubjectCatalogId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_AcademicPrograms_Department_Code",
                table: "AcademicPrograms",
                columns: new[] { "DepartmentId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentScoreCorrections_AssessmentScoreRecordId_Correcti~",
                table: "AssessmentScoreCorrections",
                columns: new[] { "AssessmentScoreRecordId", "CorrectionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentScoreCorrections_CorrectedByUserId",
                table: "AssessmentScoreCorrections",
                column: "CorrectedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentScoreRecords_ClassOfferingId_EnrollmentId",
                table: "AssessmentScoreRecords",
                columns: new[] { "ClassOfferingId", "EnrollmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentScoreRecords_ComponentItemId_EnrollmentId",
                table: "AssessmentScoreRecords",
                columns: new[] { "ComponentItemId", "EnrollmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentScoreRecords_EncodedByUserId",
                table: "AssessmentScoreRecords",
                column: "EncodedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentScoreRecords_EnrollmentId_ClassOfferingId",
                table: "AssessmentScoreRecords",
                columns: new[] { "EnrollmentId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_AssessmentScoreRecords_GradingConfigurationRevisionId",
                table: "AssessmentScoreRecords",
                column: "GradingConfigurationRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrectionHistories_AttendanceRecordId_ChangedAtU~",
                table: "AttendanceCorrectionHistories",
                columns: new[] { "AttendanceRecordId", "ChangedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrectionHistories_ChangedByUserId",
                table: "AttendanceCorrectionHistories",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceMeetings_CancelledByUserId",
                table: "AttendanceMeetings",
                column: "CancelledByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceMeetings_ConductedByUserId",
                table: "AttendanceMeetings",
                column: "ConductedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceMeetings_CreatedByUserId",
                table: "AttendanceMeetings",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceMeetings_ReplacesMeetingId_ClassOfferingId",
                table: "AttendanceMeetings",
                columns: new[] { "ReplacesMeetingId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceMeetings_UpdatedByUserId",
                table: "AttendanceMeetings",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_AttendanceMeetings_ActiveSlot",
                table: "AttendanceMeetings",
                columns: new[] { "ClassOfferingId", "MeetingDate", "StartTime" },
                unique: true,
                filter: "\"Status\" <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_AttendancePolicies_CreatedByUserId",
                table: "AttendancePolicies",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendancePolicies_Name_Version",
                table: "AttendancePolicies",
                columns: new[] { "Name", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendancePolicies_PublishedByUserId",
                table: "AttendancePolicies",
                column: "PublishedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendancePolicies_RetiredByUserId",
                table: "AttendancePolicies",
                column: "RetiredByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_AttendanceMeetingId_ClassOfferingId",
                table: "AttendanceRecords",
                columns: new[] { "AttendanceMeetingId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_EnrollmentId_ClassOfferingId",
                table: "AttendanceRecords",
                columns: new[] { "EnrollmentId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_RecordedByUserId",
                table: "AttendanceRecords",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_UpdatedByUserId",
                table: "AttendanceRecords",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_AttendanceRecords_Meeting_Enrollment",
                table: "AttendanceRecords",
                columns: new[] { "AttendanceMeetingId", "EnrollmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendancePolicies_AssignedByUserId",
                table: "ClassAttendancePolicies",
                column: "AssignedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendancePolicies_AttendancePolicyId",
                table: "ClassAttendancePolicies",
                column: "AttendancePolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendancePolicyChanges_ChangedByUserId",
                table: "ClassAttendancePolicyChanges",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendancePolicyChanges_ClassOfferingId_ChangedAtUtc",
                table: "ClassAttendancePolicyChanges",
                columns: new[] { "ClassOfferingId", "ChangedAtUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendancePolicyChanges_NewPolicyId",
                table: "ClassAttendancePolicyChanges",
                column: "NewPolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendancePolicyChanges_PreviousAssignedByUserId",
                table: "ClassAttendancePolicyChanges",
                column: "PreviousAssignedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendancePolicyChanges_PreviousPolicyId",
                table: "ClassAttendancePolicyChanges",
                column: "PreviousPolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_Colleges_Code",
                table: "Colleges",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CollegeSecretaryAssignments_AssignedByUserId",
                table: "CollegeSecretaryAssignments",
                column: "AssignedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CollegeSecretaryAssignments_College_AssignedAt",
                table: "CollegeSecretaryAssignments",
                columns: new[] { "CollegeId", "AssignedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CollegeSecretaryAssignments_EndedByUserId",
                table: "CollegeSecretaryAssignments",
                column: "EndedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CollegeSecretaryAssignments_User_EndedAt",
                table: "CollegeSecretaryAssignments",
                columns: new[] { "UserId", "EndedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_CollegeSecretaryAssignments_ActiveCollege",
                table: "CollegeSecretaryAssignments",
                column: "CollegeId",
                unique: true,
                filter: "\"EndedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_CollegeSecretaryAssignments_ActiveUser",
                table: "CollegeSecretaryAssignments",
                column: "UserId",
                unique: true,
                filter: "\"EndedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_CurriculumVersions_Program_Code",
                table: "CurriculumVersions",
                columns: new[] { "AcademicProgramId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentHeadAssignments_AssignedByUserId",
                table: "DepartmentHeadAssignments",
                column: "AssignedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentHeadAssignments_Department_AssignedAt",
                table: "DepartmentHeadAssignments",
                columns: new[] { "DepartmentId", "AssignedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentHeadAssignments_EndedByUserId",
                table: "DepartmentHeadAssignments",
                column: "EndedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentHeadAssignments_User_EndedAt",
                table: "DepartmentHeadAssignments",
                columns: new[] { "UserId", "EndedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_DepartmentHeadAssignments_ActiveDepartment",
                table: "DepartmentHeadAssignments",
                column: "DepartmentId",
                unique: true,
                filter: "\"EndedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_CollegeId_Code",
                table: "Departments",
                columns: new[] { "CollegeId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FacultyDevelopmentPlans_TeacherProfileId_PeriodStart",
                table: "FacultyDevelopmentPlans",
                columns: new[] { "TeacherProfileId", "PeriodStart" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FacultyMeetingReports_AttendanceMeetingId_ClassOfferingId",
                table: "FacultyMeetingReports",
                columns: new[] { "AttendanceMeetingId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_FacultyMeetingReports_AttendanceMeetingId_Revision",
                table: "FacultyMeetingReports",
                columns: new[] { "AttendanceMeetingId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FacultyMeetingReports_ClassOfferingId",
                table: "FacultyMeetingReports",
                column: "ClassOfferingId");

            migrationBuilder.CreateIndex(
                name: "IX_FacultyMeetingReports_RecordedByUserId",
                table: "FacultyMeetingReports",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_FacultyPerformancePlans_TeacherProfileId_ReportingYear_Half",
                table: "FacultyPerformancePlans",
                columns: new[] { "TeacherProfileId", "ReportingYear", "Half" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FacultyPerformanceReviews_TeacherProfileId_ReportingYear_Ha~",
                table: "FacultyPerformanceReviews",
                columns: new[] { "TeacherProfileId", "ReportingYear", "Half" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FacultyTrainingOpportunities_ProviderId",
                table: "FacultyTrainingOpportunities",
                column: "ProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_FacultyTrainingProviders_SuggestedByTeacherProfileId",
                table: "FacultyTrainingProviders",
                column: "SuggestedByTeacherProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_GradingConfigurationRevisions_CreatedByUserId",
                table: "GradingConfigurationRevisions",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GradingConfigurationRevisions_Department_Status",
                table: "GradingConfigurationRevisions",
                columns: new[] { "DepartmentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_GradingConfigurationRevisions_PresentedByUserId",
                table: "GradingConfigurationRevisions",
                column: "PresentedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GradingConfigurationRevisions_PreviousRevisionId",
                table: "GradingConfigurationRevisions",
                column: "PreviousRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_GradingConfigurationRevisions_ReviewedByUserId",
                table: "GradingConfigurationRevisions",
                column: "ReviewedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GradingConfigurationRevisions_SubmittedByUserId",
                table: "GradingConfigurationRevisions",
                column: "SubmittedByUserId");

            migrationBuilder.CreateIndex(
                name: "UX_GradingConfigurationRevisions_Class_Revision",
                table: "GradingConfigurationRevisions",
                columns: new[] { "ClassOfferingId", "RevisionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_GradingConfigurationRevisions_InProgress",
                table: "GradingConfigurationRevisions",
                column: "ClassOfferingId",
                unique: true,
                filter: "\"Status\" IN (0, 1, 4)");

            migrationBuilder.CreateIndex(
                name: "UX_GradingConfigurationRevisions_Locked",
                table: "GradingConfigurationRevisions",
                columns: new[] { "ClassOfferingId", "Status" },
                unique: true,
                filter: "\"Status\" = 5");

            migrationBuilder.CreateIndex(
                name: "IX_ParticipationOpportunityEvents_AttendanceMeetingId_ClassOff~",
                table: "ParticipationOpportunityEvents",
                columns: new[] { "AttendanceMeetingId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_ParticipationOpportunityEvents_ClassOfferingId_EnrollmentId",
                table: "ParticipationOpportunityEvents",
                columns: new[] { "ClassOfferingId", "EnrollmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ParticipationOpportunityEvents_EnrollmentId_ClassOfferingId",
                table: "ParticipationOpportunityEvents",
                columns: new[] { "EnrollmentId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_ParticipationOpportunityEvents_OpportunityKey_Revision",
                table: "ParticipationOpportunityEvents",
                columns: new[] { "OpportunityKey", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParticipationOpportunityEvents_RecordedByUserId",
                table: "ParticipationOpportunityEvents",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentAcademicConsultations_ClassOfferingId_EnrollmentId",
                table: "StudentAcademicConsultations",
                columns: new[] { "ClassOfferingId", "EnrollmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentAcademicConsultations_EnrollmentId_ClassOfferingId",
                table: "StudentAcademicConsultations",
                columns: new[] { "EnrollmentId", "ClassOfferingId" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentAcademicConsultations_RecordedByUserId",
                table: "StudentAcademicConsultations",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentAcademicTermSnapshots_RecordedByUserId",
                table: "StudentAcademicTermSnapshots",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentAcademicTermSnapshots_StudentUserId_StudentNumber_Sc~",
                table: "StudentAcademicTermSnapshots",
                columns: new[] { "StudentUserId", "StudentNumber", "SchoolYearStart", "Term", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudentResidencySnapshots_RecordedByUserId",
                table: "StudentResidencySnapshots",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentResidencySnapshots_StudentUserId_StudentNumber_Revis~",
                table: "StudentResidencySnapshots",
                columns: new[] { "StudentUserId", "StudentNumber", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubjectReviewHistories_ActorUserId",
                table: "SubjectReviewHistories",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SubjectReviewHistories_SubjectCatalogId",
                table: "SubjectReviewHistories",
                column: "SubjectCatalogId");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherProfiles_DepartmentId",
                table: "TeacherProfiles",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_TeacherProfiles_UserId",
                table: "TeacherProfiles",
                column: "UserId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ClassOfferings_SubjectCatalogs_SubjectCatalogId",
                table: "ClassOfferings",
                column: "SubjectCatalogId",
                principalTable: "SubjectCatalogs",
                principalColumn: "SubjectCatalogId",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ClassOfferings_TeacherProfiles_TeacherProfileId",
                table: "ClassOfferings",
                column: "TeacherProfileId",
                principalTable: "TeacherProfiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SubjectCatalogs_AspNetUsers_ReviewedByUserId",
                table: "SubjectCatalogs",
                column: "ReviewedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SubjectCatalogs_AspNetUsers_SubmittedByUserId",
                table: "SubjectCatalogs",
                column: "SubmittedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SubjectCatalogs_CurriculumVersions_CurriculumVersionId",
                table: "SubjectCatalogs",
                column: "CurriculumVersionId",
                principalTable: "CurriculumVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SubjectCatalogs_Departments_DepartmentId",
                table: "SubjectCatalogs",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SubjectCatalogs_SubjectCatalogs_PreviousSubjectVersionId",
                table: "SubjectCatalogs",
                column: "PreviousSubjectVersionId",
                principalTable: "SubjectCatalogs",
                principalColumn: "SubjectCatalogId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ClassOfferings_SubjectCatalogs_SubjectCatalogId",
                table: "ClassOfferings");

            migrationBuilder.DropForeignKey(
                name: "FK_ClassOfferings_TeacherProfiles_TeacherProfileId",
                table: "ClassOfferings");

            migrationBuilder.DropForeignKey(
                name: "FK_SubjectCatalogs_AspNetUsers_ReviewedByUserId",
                table: "SubjectCatalogs");

            migrationBuilder.DropForeignKey(
                name: "FK_SubjectCatalogs_AspNetUsers_SubmittedByUserId",
                table: "SubjectCatalogs");

            migrationBuilder.DropForeignKey(
                name: "FK_SubjectCatalogs_CurriculumVersions_CurriculumVersionId",
                table: "SubjectCatalogs");

            migrationBuilder.DropForeignKey(
                name: "FK_SubjectCatalogs_Departments_DepartmentId",
                table: "SubjectCatalogs");

            migrationBuilder.DropForeignKey(
                name: "FK_SubjectCatalogs_SubjectCatalogs_PreviousSubjectVersionId",
                table: "SubjectCatalogs");

            migrationBuilder.DropTable(
                name: "AssessmentScoreCorrections");

            migrationBuilder.DropTable(
                name: "AttendanceCorrectionHistories");

            migrationBuilder.DropTable(
                name: "ClassAttendancePolicyChanges");

            migrationBuilder.DropTable(
                name: "CollegeSecretaryAssignments");

            migrationBuilder.DropTable(
                name: "CurriculumVersions");

            migrationBuilder.DropTable(
                name: "DepartmentHeadAssignments");

            migrationBuilder.DropTable(
                name: "FacultyDevelopmentPlans");

            migrationBuilder.DropTable(
                name: "FacultyMeetingReports");

            migrationBuilder.DropTable(
                name: "FacultyPerformancePlans");

            migrationBuilder.DropTable(
                name: "FacultyPerformanceReviews");

            migrationBuilder.DropTable(
                name: "FacultyTrainingOpportunities");

            migrationBuilder.DropTable(
                name: "ParticipationOpportunityEvents");

            migrationBuilder.DropTable(
                name: "StudentAcademicConsultations");

            migrationBuilder.DropTable(
                name: "StudentAcademicTermSnapshots");

            migrationBuilder.DropTable(
                name: "StudentResidencySnapshots");

            migrationBuilder.DropTable(
                name: "SubjectReviewHistories");

            migrationBuilder.DropTable(
                name: "AssessmentScoreRecords");

            migrationBuilder.DropTable(
                name: "AttendanceRecords");

            migrationBuilder.DropTable(
                name: "AcademicPrograms");

            migrationBuilder.DropTable(
                name: "FacultyTrainingProviders");

            migrationBuilder.DropTable(
                name: "GradingConfigurationRevisions");

            migrationBuilder.DropTable(
                name: "AttendanceMeetings");

            migrationBuilder.DropTable(
                name: "TeacherProfiles");

            migrationBuilder.DropTable(
                name: "ClassAttendancePolicies");

            migrationBuilder.DropTable(
                name: "Departments");

            migrationBuilder.DropTable(
                name: "AttendancePolicies");

            migrationBuilder.DropTable(
                name: "Colleges");

            migrationBuilder.DropIndex(
                name: "IX_SubjectCatalogs_DepartmentId",
                table: "SubjectCatalogs");

            migrationBuilder.DropIndex(
                name: "IX_SubjectCatalogs_PreviousSubjectVersionId",
                table: "SubjectCatalogs");

            migrationBuilder.DropIndex(
                name: "IX_SubjectCatalogs_ReviewedByUserId",
                table: "SubjectCatalogs");

            migrationBuilder.DropIndex(
                name: "IX_SubjectCatalogs_SubmittedByUserId",
                table: "SubjectCatalogs");

            migrationBuilder.DropIndex(
                name: "UX_SubjectCatalog_Curriculum_Code",
                table: "SubjectCatalogs");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Enrollments_EnrollmentId_ClassOfferingId",
                table: "Enrollments");

            migrationBuilder.DropIndex(
                name: "UX_ClassOfferings_Teacher_Catalog",
                table: "ClassOfferings");

            migrationBuilder.DropIndex(
                name: "UX_ClassOfferings_Teacher_Legacy",
                table: "ClassOfferings");

            migrationBuilder.DropIndex(
                name: "UX_ClassOfferings_Unassigned_Catalog",
                table: "ClassOfferings");

            migrationBuilder.DropIndex(
                name: "UX_ClassOfferings_Unassigned_Legacy",
                table: "ClassOfferings");

            migrationBuilder.DropColumn(
                name: "AdminRemarks",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "ApprovalStatus",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "CurriculumVersionId",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "NormalizedSubjectCode",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "PreviousSubjectVersionId",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "ReviewedAtUtc",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "ReviewedByUserId",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "Semester",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "SubmittedAtUtc",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "SubmittedByUserId",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "SupportingReference",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "TeacherRemarks",
                table: "SubjectCatalogs");

            migrationBuilder.DropColumn(
                name: "ActivityRecordedAtUtc",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "ActivityRecordedByUserId",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "ActivityRemarks",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "ActivityTitle",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "IsMaxScoreConfirmed",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "MaxScoreConfirmedAtUtc",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "MaxScoreConfirmedByUserId",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "Period",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "SubmissionDeadlineHistoryJson",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "WeeklyStatus",
                table: "ComponentItems");

            migrationBuilder.DropColumn(
                name: "SubjectCatalogId",
                table: "ClassOfferings");

            migrationBuilder.DropColumn(
                name: "TeacherProfileId",
                table: "ClassOfferings");

            migrationBuilder.CreateIndex(
                name: "IX_ClassOfferings_SubjectCode_Term_SchoolYear_CourseYearSectio~",
                table: "ClassOfferings",
                columns: new[] { "SubjectCode", "Term", "SchoolYear", "CourseYearSection", "ClassType" },
                unique: true);
        }
    }
}
