using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GradeProgressMonitoring.Data;

public static class DevelopmentDatabaseUpgrade
{
    public static async Task ApplyAsync(ApplicationDbContext db)
    {
        if (!db.Database.IsSqlite())
        {
            throw new InvalidOperationException(
                "This database upgrade is intended only for SQLite.");
        }

        await using var transaction =
            await db.Database.BeginTransactionAsync();


        // ==================================================
        // TEACHER PROFILES TABLE
        // ==================================================

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "TeacherProfiles"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "FullName" TEXT NOT NULL,
                "UserId" TEXT NOT NULL,
                "DepartmentId" INTEGER NOT NULL,
                "ApprovalStatus" INTEGER NOT NULL,
                "RegisteredAtUtc" TEXT NOT NULL,
                "ApprovedAtUtc" TEXT NULL,

                FOREIGN KEY ("UserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("DepartmentId")
                    REFERENCES "Departments" ("Id")
                    ON DELETE RESTRICT
            );
            """
        );


        // Existing accounts keep a NULL position until the faculty member saves one.
        await AddColumnIfMissingAsync(db, transaction, "TeacherProfiles", "FacultyPosition", "TEXT NULL");


        // ==================================================
        // DEPARTMENT HEAD ASSIGNMENTS TABLE
        // ==================================================

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "DepartmentHeadAssignments"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "DepartmentId" INTEGER NOT NULL,
                "UserId" TEXT NOT NULL,
                "AssignedByUserId" TEXT NOT NULL,
                "AssignedAtUtc" TEXT NOT NULL,
                "EndedAtUtc" TEXT NULL,
                "EndedByUserId" TEXT NULL,
                "EndReason" TEXT NULL,

                FOREIGN KEY ("DepartmentId")
                    REFERENCES "Departments" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("UserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("AssignedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("EndedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT
            );
            """
        );


        // ==================================================
        // COLLEGE SECRETARY ASSIGNMENTS TABLE
        // ==================================================

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "CollegeSecretaryAssignments"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "CollegeId" INTEGER NOT NULL,
                "UserId" TEXT NOT NULL,
                "AssignedByUserId" TEXT NOT NULL,
                "AssignedAtUtc" TEXT NOT NULL,
                "EndedAtUtc" TEXT NULL,
                "EndedByUserId" TEXT NULL,
                "EndReason" TEXT NULL,

                FOREIGN KEY ("CollegeId")
                    REFERENCES "Colleges" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("UserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("AssignedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("EndedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT
            );
            """
        );


        // ==================================================
        // ACADEMIC PROGRAMS TABLE
        // ==================================================

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "AcademicPrograms"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "Code" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "DepartmentId" INTEGER NOT NULL,
                "IsActive" INTEGER NOT NULL,

                FOREIGN KEY ("DepartmentId")
                    REFERENCES "Departments" ("Id")
                    ON DELETE RESTRICT
            );
            """
        );


        // ==================================================
        // CURRICULUM VERSIONS TABLE
        // ==================================================

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "CurriculumVersions"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "AcademicProgramId" INTEGER NOT NULL,
                "Code" TEXT NOT NULL,
                "Name" TEXT NOT NULL,
                "EffectiveSchoolYear" TEXT NULL,
                "Remarks" TEXT NULL,
                "IsActive" INTEGER NOT NULL,

                FOREIGN KEY ("AcademicProgramId")
                    REFERENCES "AcademicPrograms" ("Id")
                    ON DELETE RESTRICT
            );
            """
        );


        // ==================================================
        // UPDATE EXISTING SUBJECT CATALOG
        // ==================================================

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "CurriculumVersionId",
            """
            INTEGER NULL
            REFERENCES "CurriculumVersions" ("Id")
            ON DELETE RESTRICT
            """);

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "PreviousSubjectVersionId",
            """
            INTEGER NULL
            REFERENCES "SubjectCatalogs" ("SubjectCatalogId")
            ON DELETE RESTRICT
            """);

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "NormalizedSubjectCode",
            "TEXT NOT NULL DEFAULT ''");

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "DepartmentId",
            """
            INTEGER NULL
            REFERENCES "Departments" ("Id")
            ON DELETE RESTRICT
            """);

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "SubmittedByUserId",
            """
            TEXT NULL
            REFERENCES "AspNetUsers" ("Id")
            ON DELETE RESTRICT
            """);

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "SubmittedAtUtc",
            "TEXT NULL");

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "TeacherRemarks",
            "TEXT NULL");

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "SupportingReference",
            "TEXT NULL");

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "ReviewedByUserId",
            """
            TEXT NULL
            REFERENCES "AspNetUsers" ("Id")
            ON DELETE RESTRICT
            """);

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "ReviewedAtUtc",
            "TEXT NULL");

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "AdminRemarks",
            "TEXT NULL");


        // ==================================================
        // PRESCRIBED SEMESTER IN THE CURRICULUM
        // ==================================================

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "Semester",
            "TEXT NULL");


        // Existing subjects must undergo verification.
        // LegacyUnverified = 4.

        await AddColumnIfMissingAsync(
            db, transaction,
            "SubjectCatalogs",
            "ApprovalStatus",
            "INTEGER NOT NULL DEFAULT 4");


        // Normalize existing subject codes.

        await db.Database.ExecuteSqlRawAsync(
            """
            UPDATE "SubjectCatalogs"
            SET "NormalizedSubjectCode" =
                UPPER(TRIM("SubjectCode"))
            WHERE "NormalizedSubjectCode" = '';
            """
        );


        // ==================================================
        // SUBJECT REVIEW HISTORY TABLE
        // ==================================================

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "SubjectReviewHistories"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "SubjectCatalogId" INTEGER NOT NULL,
                "ActorUserId" TEXT NOT NULL,
                "Action" INTEGER NOT NULL,
                "PreviousStatus" INTEGER NULL,
                "NewStatus" INTEGER NOT NULL,
                "Remarks" TEXT NULL,
                "SubjectSnapshotJson" TEXT NULL,
                "OccurredAtUtc" TEXT NOT NULL,

                FOREIGN KEY ("SubjectCatalogId")
                    REFERENCES "SubjectCatalogs" ("SubjectCatalogId")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("ActorUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT
            );
            """
        );


        // ==================================================
        // CLASS OFFERING RELATIONSHIPS
        // ==================================================

        await AddColumnIfMissingAsync(
            db, transaction,
            "ClassOfferings",
            "TeacherProfileId",
            """
            INTEGER NULL
            REFERENCES "TeacherProfiles" ("Id")
            ON DELETE RESTRICT
            """);

        await AddColumnIfMissingAsync(
            db, transaction,
            "ClassOfferings",
            "SubjectCatalogId",
            """
            INTEGER NULL
            REFERENCES "SubjectCatalogs" ("SubjectCatalogId")
            ON DELETE RESTRICT
            """);


        // ==================================================
        // ASSESSMENT CLASSIFICATION AND SCORE CONFIRMATION
        // ==================================================

        await AddColumnIfMissingAsync(
            db, transaction,
            "ComponentItems",
            "Period",
            "INTEGER NOT NULL DEFAULT 0");

        await AddColumnIfMissingAsync(
            db, transaction,
            "ComponentItems",
            "Kind",
            "INTEGER NOT NULL DEFAULT 0");

        await AddColumnIfMissingAsync(
            db, transaction,
            "ComponentItems",
            "IsMaxScoreConfirmed",
            "INTEGER NOT NULL DEFAULT 0");

        await AddColumnIfMissingAsync(
            db, transaction,
            "ComponentItems",
            "MaxScoreConfirmedByUserId",
            "TEXT NULL");

        await AddColumnIfMissingAsync(
            db, transaction,
            "ComponentItems",
            "MaxScoreConfirmedAtUtc",
            "TEXT NULL");


        // ==================================================
        // WEEKLY ACTIVITY DOCUMENTATION
        // ==================================================

        await AddColumnIfMissingAsync(
            db, transaction, "ComponentItems", "WeeklyStatus",
            "INTEGER NOT NULL DEFAULT 0");

        await AddColumnIfMissingAsync(
            db, transaction, "ComponentItems", "ActivityTitle", "TEXT NULL");

        await AddColumnIfMissingAsync(
            db, transaction, "ComponentItems", "ActivityRemarks", "TEXT NULL");

        await AddColumnIfMissingAsync(
            db, transaction, "ComponentItems", "ActivityRecordedByUserId", "TEXT NULL");

        await AddColumnIfMissingAsync(
            db, transaction, "ComponentItems", "ActivityRecordedAtUtc", "TEXT NULL");

        // Original deadline and every authorized extension are kept together.
        await AddColumnIfMissingAsync(
            db, transaction, "ComponentItems", "SubmissionDeadlineHistoryJson", "TEXT NULL");

        // Existing maximums and scores are deliberately not rewritten.
        // Unrecorded activity slots require documentation before new setup.


        // ==================================================
        // GRADING CONFIGURATION REVISIONS TABLE
        // ==================================================

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "GradingConfigurationRevisions"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,

                "ClassOfferingId" INTEGER NOT NULL,

                "DepartmentId" INTEGER NOT NULL,

                "RevisionNumber" INTEGER NOT NULL,

                "PreviousRevisionId" INTEGER NULL,

                "ConfigurationJson" TEXT NOT NULL,

                "OpenAllItemsForEncoding" INTEGER NOT NULL,

                "Status" INTEGER NOT NULL,

                "ChangeJustification" TEXT NULL,

                "CreatedByUserId" TEXT NOT NULL,

                "CreatedAtUtc" TEXT NOT NULL,

                "UpdatedAtUtc" TEXT NULL,

                "SubmittedByUserId" TEXT NULL,

                "SubmittedAtUtc" TEXT NULL,

                "ReviewedByUserId" TEXT NULL,

                "ReviewedAtUtc" TEXT NULL,

                "ReviewRemarks" TEXT NULL,

                "ResponsibilityAcknowledged" INTEGER NOT NULL,

                "ResponsibilityStatement" TEXT NULL,

                "PresentedByUserId" TEXT NULL,

                "PresentedAtUtc" TEXT NULL,

                "PresentationRecordedAtUtc" TEXT NULL,

                "PresentationRemarks" TEXT NULL,

                "ActivatedAtUtc" TEXT NULL,

                "LockedAtUtc" TEXT NULL,

                "SupersededAtUtc" TEXT NULL,


                FOREIGN KEY ("ClassOfferingId")
                    REFERENCES "ClassOfferings" ("ClassOfferingId")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("DepartmentId")
                    REFERENCES "Departments" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("PreviousRevisionId")
                    REFERENCES "GradingConfigurationRevisions" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("CreatedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("SubmittedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("ReviewedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,

                FOREIGN KEY ("PresentedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT
            );
            """
        );


        // ==================================================
        // GRADING CONFIGURATION REVISION INDEXES
        // ==================================================

        string[] gradingRevisionIndexes =
        [
            // Unique revision numbers per class offering.

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_GradingConfigurationRevisions_Class_Revision"
            ON "GradingConfigurationRevisions"
                ("ClassOfferingId", "RevisionNumber");
            """,


            // Department-level configuration monitoring.

            """
            CREATE INDEX IF NOT EXISTS
                "IX_GradingConfigurationRevisions_Department_Status"
            ON "GradingConfigurationRevisions"
                ("DepartmentId", "Status");
            """,


            // Only one locked configuration per class.

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_GradingConfigurationRevisions_Locked"
            ON "GradingConfigurationRevisions"
                ("ClassOfferingId", "Status")
            WHERE "Status" = 5;
            """,


            // Only one ongoing configuration workflow per class.

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_GradingConfigurationRevisions_InProgress"
            ON "GradingConfigurationRevisions"
                ("ClassOfferingId")
            WHERE "Status" IN (0, 1, 4);
            """,


            // Previous revision relationship.

            """
            CREATE INDEX IF NOT EXISTS
                "IX_GradingConfigurationRevisions_PreviousRevisionId"
            ON "GradingConfigurationRevisions"
                ("PreviousRevisionId");
            """,


            // Creator relationship.

            """
            CREATE INDEX IF NOT EXISTS
                "IX_GradingConfigurationRevisions_CreatedByUserId"
            ON "GradingConfigurationRevisions"
                ("CreatedByUserId");
            """,


            // Submitter relationship.

            """
            CREATE INDEX IF NOT EXISTS
                "IX_GradingConfigurationRevisions_SubmittedByUserId"
            ON "GradingConfigurationRevisions"
                ("SubmittedByUserId");
            """,


            // Reviewer relationship.

            """
            CREATE INDEX IF NOT EXISTS
                "IX_GradingConfigurationRevisions_ReviewedByUserId"
            ON "GradingConfigurationRevisions"
                ("ReviewedByUserId");
            """,


            // Presenter relationship.

            """
            CREATE INDEX IF NOT EXISTS
                "IX_GradingConfigurationRevisions_PresentedByUserId"
            ON "GradingConfigurationRevisions"
                ("PresentedByUserId");
            """
        ];

        foreach (var statement in gradingRevisionIndexes)
        {
            await db.Database.ExecuteSqlRawAsync(statement);
        }


        // ==================================================
        // DATABASE INDEXES AND DUPLICATE PREVENTION
        // ==================================================

        string[] indexStatements =
        [
            // Teacher profiles

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "IX_TeacherProfiles_UserId"
            ON "TeacherProfiles" ("UserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_TeacherProfiles_DepartmentId"
            ON "TeacherProfiles" ("DepartmentId");
            """,


            // Department head assignments

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_DepartmentHeadAssignments_ActiveDepartment"
            ON "DepartmentHeadAssignments" ("DepartmentId")
            WHERE "EndedAtUtc" IS NULL;
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_DepartmentHeadAssignments_Department_AssignedAt"
            ON "DepartmentHeadAssignments"
                ("DepartmentId", "AssignedAtUtc");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_DepartmentHeadAssignments_User_EndedAt"
            ON "DepartmentHeadAssignments"
                ("UserId", "EndedAtUtc");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_DepartmentHeadAssignments_AssignedByUserId"
            ON "DepartmentHeadAssignments" ("AssignedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_DepartmentHeadAssignments_EndedByUserId"
            ON "DepartmentHeadAssignments" ("EndedByUserId");
            """,


            // College secretary assignments

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_CollegeSecretaryAssignments_ActiveCollege"
            ON "CollegeSecretaryAssignments" ("CollegeId")
            WHERE "EndedAtUtc" IS NULL;
            """,

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_CollegeSecretaryAssignments_ActiveUser"
            ON "CollegeSecretaryAssignments" ("UserId")
            WHERE "EndedAtUtc" IS NULL;
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_CollegeSecretaryAssignments_College_AssignedAt"
            ON "CollegeSecretaryAssignments"
                ("CollegeId", "AssignedAtUtc");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_CollegeSecretaryAssignments_User_EndedAt"
            ON "CollegeSecretaryAssignments"
                ("UserId", "EndedAtUtc");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_CollegeSecretaryAssignments_AssignedByUserId"
            ON "CollegeSecretaryAssignments" ("AssignedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_CollegeSecretaryAssignments_EndedByUserId"
            ON "CollegeSecretaryAssignments" ("EndedByUserId");
            """,


            // Academic programs

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_AcademicPrograms_Department_Code"
            ON "AcademicPrograms" ("DepartmentId", "Code");
            """,


            // Curriculum versions

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_CurriculumVersions_Program_Code"
            ON "CurriculumVersions"
                ("AcademicProgramId", "Code");
            """,


            // Subject catalog duplicate prevention

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_SubjectCatalog_Curriculum_Code"
            ON "SubjectCatalogs"
                ("CurriculumVersionId", "NormalizedSubjectCode")
            WHERE "CurriculumVersionId" IS NOT NULL;
            """,


            // Subject catalog relationship indexes

            """
            CREATE INDEX IF NOT EXISTS
                "IX_SubjectCatalogs_DepartmentId"
            ON "SubjectCatalogs" ("DepartmentId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_SubjectCatalogs_PreviousSubjectVersionId"
            ON "SubjectCatalogs" ("PreviousSubjectVersionId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_SubjectCatalogs_SubmittedByUserId"
            ON "SubjectCatalogs" ("SubmittedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_SubjectCatalogs_ReviewedByUserId"
            ON "SubjectCatalogs" ("ReviewedByUserId");
            """,


            // Subject review history

            """
            CREATE INDEX IF NOT EXISTS
                "IX_SubjectReviewHistories_SubjectCatalogId"
            ON "SubjectReviewHistories" ("SubjectCatalogId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_SubjectReviewHistories_ActorUserId"
            ON "SubjectReviewHistories" ("ActorUserId");
            """,


            // Teacher-owned, catalog-linked classes

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_ClassOfferings_Teacher_Catalog"
            ON "ClassOfferings"
            (
                "TeacherProfileId",
                "SubjectCatalogId",
                "Term",
                "SchoolYear",
                "CourseYearSection",
                "ClassType"
            )
            WHERE "TeacherProfileId" IS NOT NULL
              AND "SubjectCatalogId" IS NOT NULL;
            """,


            // Teacher-owned legacy classes

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_ClassOfferings_Teacher_Legacy"
            ON "ClassOfferings"
            (
                "TeacherProfileId",
                "SubjectCode",
                "Term",
                "SchoolYear",
                "CourseYearSection",
                "ClassType"
            )
            WHERE "TeacherProfileId" IS NOT NULL
              AND "SubjectCatalogId" IS NULL;
            """,


            // Unassigned, catalog-linked classes

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_ClassOfferings_Unassigned_Catalog"
            ON "ClassOfferings"
            (
                "SubjectCatalogId",
                "Term",
                "SchoolYear",
                "CourseYearSection",
                "ClassType"
            )
            WHERE "TeacherProfileId" IS NULL
              AND "SubjectCatalogId" IS NOT NULL;
            """,


            // Unassigned legacy classes

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_ClassOfferings_Unassigned_Legacy"
            ON "ClassOfferings"
            (
                "SubjectCode",
                "Term",
                "SchoolYear",
                "CourseYearSection",
                "ClassType"
            )
            WHERE "TeacherProfileId" IS NULL
              AND "SubjectCatalogId" IS NULL;
            """
        ];

        foreach (var statement in indexStatements)
        {
            await db.Database.ExecuteSqlRawAsync(statement);
        }


        // ==================================================
        // REMOVE SUPERSEDED CLASS OFFERING INDEXES
        // ==================================================

        await db.Database.ExecuteSqlRawAsync(
            """
            DROP INDEX IF EXISTS
                "UX_ClassOfferings_Teacher";
            """
        );

        await db.Database.ExecuteSqlRawAsync(
            """
            DROP INDEX IF EXISTS
                "UX_ClassOfferings_Unassigned";
            """
        );

        await db.Database.ExecuteSqlRawAsync(
            """
            DROP INDEX IF EXISTS
                "IX_ClassOfferings_SubjectCode_Term_SchoolYear_CourseYearSection_ClassType";
            """
        );


        // ==================================================
        // ATTENDANCE TABLES AND INDEXES
        // ==================================================
        string[] attendanceStatements =
        [
            """
            CREATE TABLE IF NOT EXISTS "AttendancePolicies"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "Name" TEXT NOT NULL,
                "PolicyReference" TEXT NOT NULL,
                "Version" TEXT NOT NULL,
                "CountingBasis" INTEGER NOT NULL,
                "CountingMethod" INTEGER NOT NULL DEFAULT 0,
                "ThresholdUnit" INTEGER NOT NULL,
                "AbsenceWarningThreshold" TEXT NOT NULL,
                "AbsenceDropReviewThreshold" TEXT NOT NULL,
                "DropReviewWhenExceeded" INTEGER NOT NULL,
                "LateArrivalsPerAbsence" INTEGER NULL,
                "AbsenceUnitsPerLateGroup" TEXT NULL,
                "LateWarningThreshold" INTEGER NULL,
                "LateDropReviewThreshold" INTEGER NULL,
                "ExcusedAbsences" INTEGER NOT NULL,
                "CreatedByUserId" TEXT NOT NULL,
                "CreatedAtUtc" TEXT NOT NULL,
                "PublishedByUserId" TEXT NULL,
                "PublishedAtUtc" TEXT NULL,
                "RetiredByUserId" TEXT NULL,
                "RetiredAtUtc" TEXT NULL,
                FOREIGN KEY ("CreatedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("PublishedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("RetiredByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT
            );
            """,

            """
            CREATE TABLE IF NOT EXISTS "ClassAttendancePolicies"
            (
                "ClassOfferingId" INTEGER NOT NULL PRIMARY KEY,
                "AttendancePolicyId" INTEGER NOT NULL,
                "AssignedByUserId" TEXT NOT NULL,
                "AssignedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("ClassOfferingId")
                    REFERENCES "ClassOfferings" ("ClassOfferingId")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("AttendancePolicyId")
                    REFERENCES "AttendancePolicies" ("Id")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("AssignedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT
            );
            """,

            """
            CREATE TABLE IF NOT EXISTS "ClassAttendancePolicyChanges"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "ClassOfferingId" INTEGER NOT NULL,
                "PreviousPolicyId" INTEGER NOT NULL,
                "NewPolicyId" INTEGER NOT NULL,
                "PreviousAssignedByUserId" TEXT NOT NULL,
                "PreviousAssignedAtUtc" TEXT NOT NULL,
                "ChangedByUserId" TEXT NOT NULL,
                "ChangedAtUtc" TEXT NOT NULL,
                "Reason" TEXT NOT NULL,
                CHECK ("PreviousPolicyId" <> "NewPolicyId"),
                FOREIGN KEY ("ClassOfferingId") REFERENCES "ClassAttendancePolicies" ("ClassOfferingId") ON DELETE RESTRICT,
                FOREIGN KEY ("PreviousPolicyId") REFERENCES "AttendancePolicies" ("Id") ON DELETE RESTRICT,
                FOREIGN KEY ("NewPolicyId") REFERENCES "AttendancePolicies" ("Id") ON DELETE RESTRICT,
                FOREIGN KEY ("PreviousAssignedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                FOREIGN KEY ("ChangedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT
            );
            """,
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ClassAttendancePolicyChanges_ClassOfferingId_ChangedAtUtc"
            ON "ClassAttendancePolicyChanges" ("ClassOfferingId", "ChangedAtUtc");
            """,
            """
            CREATE INDEX IF NOT EXISTS "IX_ClassAttendancePolicyChanges_PreviousPolicyId" ON "ClassAttendancePolicyChanges" ("PreviousPolicyId");
            """,
            """
            CREATE INDEX IF NOT EXISTS "IX_ClassAttendancePolicyChanges_NewPolicyId" ON "ClassAttendancePolicyChanges" ("NewPolicyId");
            """,
            """
            CREATE INDEX IF NOT EXISTS "IX_ClassAttendancePolicyChanges_PreviousAssignedByUserId" ON "ClassAttendancePolicyChanges" ("PreviousAssignedByUserId");
            """,
            """
            CREATE INDEX IF NOT EXISTS "IX_ClassAttendancePolicyChanges_ChangedByUserId" ON "ClassAttendancePolicyChanges" ("ChangedByUserId");
            """,

            """
            CREATE TABLE IF NOT EXISTS "AttendanceMeetings"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "ClassOfferingId" INTEGER NOT NULL,
                "MeetingDate" TEXT NOT NULL,
                "StartTime" TEXT NOT NULL,
                "EndTime" TEXT NOT NULL,
                "Status" INTEGER NOT NULL,
                "Remarks" TEXT NULL,
                "ReplacesMeetingId" INTEGER NULL,
                "CreatedByUserId" TEXT NOT NULL,
                "CreatedAtUtc" TEXT NOT NULL,
                "UpdatedByUserId" TEXT NULL,
                "UpdatedAtUtc" TEXT NULL,
                "ConductedByUserId" TEXT NULL,
                "ConductedAtUtc" TEXT NULL,
                "CancelledByUserId" TEXT NULL,
                "CancelledAtUtc" TEXT NULL,
                "CancellationReason" TEXT NULL,
                FOREIGN KEY ("ClassOfferingId")
                    REFERENCES "ClassOfferings" ("ClassOfferingId")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("ClassOfferingId")
                    REFERENCES "ClassAttendancePolicies" ("ClassOfferingId")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("ReplacesMeetingId", "ClassOfferingId")
                    REFERENCES "AttendanceMeetings" ("Id", "ClassOfferingId")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("CreatedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("UpdatedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("ConductedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("CancelledByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,
                CONSTRAINT "AK_AttendanceMeetings_Id_ClassOfferingId" UNIQUE ("Id", "ClassOfferingId"),
                CONSTRAINT "CK_AttendanceMeetings_Status" CHECK ("Status" IN (0, 1, 2)),
                CONSTRAINT "CK_AttendanceMeetings_Time" CHECK ("EndTime" > "StartTime")
            );
            """,

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_Enrollments_EnrollmentId_ClassOfferingId"
            ON "Enrollments" ("EnrollmentId", "ClassOfferingId");
            """,

            """
            CREATE TABLE IF NOT EXISTS "AttendanceRecords"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "ClassOfferingId" INTEGER NOT NULL,
                "AttendanceMeetingId" INTEGER NOT NULL,
                "EnrollmentId" INTEGER NOT NULL,
                "Status" INTEGER NOT NULL,
                "Remarks" TEXT NULL,
                "RecordedByUserId" TEXT NOT NULL,
                "RecordedAtUtc" TEXT NOT NULL,
                "UpdatedByUserId" TEXT NULL,
                "UpdatedAtUtc" TEXT NULL,
                FOREIGN KEY ("AttendanceMeetingId", "ClassOfferingId")
                    REFERENCES "AttendanceMeetings" ("Id", "ClassOfferingId")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("EnrollmentId", "ClassOfferingId")
                    REFERENCES "Enrollments" ("EnrollmentId", "ClassOfferingId")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("RecordedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("UpdatedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,
                CONSTRAINT "CK_AttendanceRecords_Status" CHECK ("Status" IN (0, 1, 2, 3, 4))
            );
            """,

            """
            CREATE TABLE IF NOT EXISTS "AttendanceCorrectionHistories"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "AttendanceRecordId" INTEGER NOT NULL,
                "PreviousStatus" INTEGER NOT NULL,
                "NewStatus" INTEGER NOT NULL,
                "PreviousRemarks" TEXT NULL,
                "NewRemarks" TEXT NULL,
                "ChangeReason" TEXT NOT NULL,
                "ChangedByUserId" TEXT NOT NULL,
                "ChangedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("AttendanceRecordId")
                    REFERENCES "AttendanceRecords" ("Id")
                    ON DELETE RESTRICT,
                FOREIGN KEY ("ChangedByUserId")
                    REFERENCES "AspNetUsers" ("Id")
                    ON DELETE RESTRICT,
                CONSTRAINT "CK_AttendanceCorrectionHistories_Status"
                    CHECK ("PreviousStatus" IN (0, 1, 2, 3, 4) AND "NewStatus" IN (0, 1, 2, 3, 4))
            );
            """,

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "IX_AttendancePolicies_Name_Version"
            ON "AttendancePolicies" ("Name", "Version");
            """,

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_AttendanceMeetings_ActiveSlot"
            ON "AttendanceMeetings" ("ClassOfferingId", "MeetingDate", "StartTime")
            WHERE "Status" <> 2;
            """,

            """
            CREATE UNIQUE INDEX IF NOT EXISTS
                "UX_AttendanceRecords_Meeting_Enrollment"
            ON "AttendanceRecords" ("AttendanceMeetingId", "EnrollmentId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendancePolicies_CreatedByUserId"
            ON "AttendancePolicies" ("CreatedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendancePolicies_PublishedByUserId"
            ON "AttendancePolicies" ("PublishedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendancePolicies_RetiredByUserId"
            ON "AttendancePolicies" ("RetiredByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_ClassAttendancePolicies_AttendancePolicyId"
            ON "ClassAttendancePolicies" ("AttendancePolicyId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_ClassAttendancePolicies_AssignedByUserId"
            ON "ClassAttendancePolicies" ("AssignedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceMeetings_ClassOfferingId"
            ON "AttendanceMeetings" ("ClassOfferingId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceMeetings_ReplacesMeetingId_ClassOfferingId"
            ON "AttendanceMeetings" ("ReplacesMeetingId", "ClassOfferingId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceMeetings_CreatedByUserId"
            ON "AttendanceMeetings" ("CreatedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceMeetings_UpdatedByUserId"
            ON "AttendanceMeetings" ("UpdatedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceMeetings_ConductedByUserId"
            ON "AttendanceMeetings" ("ConductedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceMeetings_CancelledByUserId"
            ON "AttendanceMeetings" ("CancelledByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceRecords_AttendanceMeetingId_ClassOfferingId"
            ON "AttendanceRecords" ("AttendanceMeetingId", "ClassOfferingId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceRecords_EnrollmentId_ClassOfferingId"
            ON "AttendanceRecords" ("EnrollmentId", "ClassOfferingId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceRecords_RecordedByUserId"
            ON "AttendanceRecords" ("RecordedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceRecords_UpdatedByUserId"
            ON "AttendanceRecords" ("UpdatedByUserId");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceCorrectionHistories_AttendanceRecordId_ChangedAtUtc"
            ON "AttendanceCorrectionHistories" ("AttendanceRecordId", "ChangedAtUtc");
            """,

            """
            CREATE INDEX IF NOT EXISTS
                "IX_AttendanceCorrectionHistories_ChangedByUserId"
            ON "AttendanceCorrectionHistories" ("ChangedByUserId");
            """
        ];

        foreach (var statement in attendanceStatements)
        {
            await db.Database.ExecuteSqlRawAsync(statement);
        }

        // Append-only participation opportunity records. All FKs restrict
        // deletion, including same-class enrollment and conducted meeting.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "ParticipationOpportunityEvents"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "OpportunityKey" TEXT NOT NULL,
                "Revision" INTEGER NOT NULL,
                "ClassOfferingId" INTEGER NOT NULL,
                "EnrollmentId" INTEGER NOT NULL,
                "AttendanceMeetingId" INTEGER NOT NULL,
                "Method" INTEGER NOT NULL,
                "Outcome" INTEGER NOT NULL,
                "Topic" TEXT NOT NULL,
                "StudentFeedback" TEXT NULL,
                "ChangeReason" TEXT NULL,
                "RecordedByUserId" TEXT NOT NULL,
                "RecordedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("EnrollmentId", "ClassOfferingId")
                    REFERENCES "Enrollments" ("EnrollmentId", "ClassOfferingId") ON DELETE RESTRICT,
                FOREIGN KEY ("AttendanceMeetingId", "ClassOfferingId")
                    REFERENCES "AttendanceMeetings" ("Id", "ClassOfferingId") ON DELETE RESTRICT,
                FOREIGN KEY ("RecordedByUserId")
                    REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "CK_ParticipationOpportunityEvents_Method" CHECK ("Method" IN (1,2,3,4,5,6,7)),
                CONSTRAINT "CK_ParticipationOpportunityEvents_Outcome" CHECK ("Outcome" IN (1,2,3,4,5)),
                CONSTRAINT "CK_ParticipationOpportunityEvents_Revision" CHECK (
                    "Revision" > 0 AND
                    (("Revision" = 1 AND "ChangeReason" IS NULL AND "Outcome" <> 5)
                      OR ("Revision" > 1 AND "ChangeReason" IS NOT NULL)))
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_ParticipationOpportunityEvents_OpportunityKey_Revision"
            ON "ParticipationOpportunityEvents" ("OpportunityKey", "Revision");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_ParticipationOpportunityEvents_ClassOfferingId_EnrollmentId"
            ON "ParticipationOpportunityEvents" ("ClassOfferingId", "EnrollmentId");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_ParticipationOpportunityEvents_AttendanceMeetingId_ClassOfferingId"
            ON "ParticipationOpportunityEvents" ("AttendanceMeetingId", "ClassOfferingId");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_ParticipationOpportunityEvents_EnrollmentId_ClassOfferingId"
            ON "ParticipationOpportunityEvents" ("EnrollmentId", "ClassOfferingId");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_ParticipationOpportunityEvents_RecordedByUserId"
            ON "ParticipationOpportunityEvents" ("RecordedByUserId");
            """);

        await db.ParticipationOpportunityEvents.AsNoTracking().Take(1).ToListAsync();

        // Append-only registrar-confirmed residency evidence. No inferred
        // enrollment dates, no grade changes, and no automatic dismissals.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "StudentResidencySnapshots"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "StudentUserId" TEXT NOT NULL,
                "StudentNumber" TEXT NOT NULL,
                "Revision" INTEGER NOT NULL,
                "Program" TEXT NOT NULL,
                "MaximumYears" INTEGER NOT NULL,
                "FirstAdmissionDate" TEXT NOT NULL,
                "LastEligibleDate" TEXT NOT NULL,
                "VerifiedOn" TEXT NOT NULL,
                "RegistrarReference" TEXT NOT NULL,
                "ChangeReason" TEXT NULL,
                "Withdrawn" INTEGER NOT NULL,
                "RecordedByUserId" TEXT NOT NULL,
                "RecordedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("StudentUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                FOREIGN KEY ("RecordedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "CK_StudentResidencySnapshots_MaximumYears" CHECK ("MaximumYears" BETWEEN 1 AND 50),
                CONSTRAINT "CK_StudentResidencySnapshots_Revision" CHECK (
                    "Revision" > 0 AND
                    (("Revision" = 1 AND "ChangeReason" IS NULL AND "Withdrawn" = 0)
                        OR ("Revision" > 1 AND "ChangeReason" IS NOT NULL))),
                CONSTRAINT "CK_StudentResidencySnapshots_Dates" CHECK (
                    "FirstAdmissionDate" < "LastEligibleDate" AND "FirstAdmissionDate" <= "VerifiedOn")
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_StudentResidencySnapshots_StudentUserId_StudentNumber_Revision"
            ON "StudentResidencySnapshots" ("StudentUserId", "StudentNumber", "Revision");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_StudentResidencySnapshots_RecordedByUserId"
            ON "StudentResidencySnapshots" ("RecordedByUserId");
            """);
        await db.StudentResidencySnapshots.AsNoTracking().Take(1).ToListAsync();

        // Separate, append-only term evidence and class consultation log.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "StudentAcademicTermSnapshots" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "StudentUserId" TEXT NOT NULL,
                "StudentNumber" TEXT NOT NULL,
                "SchoolYearStart" INTEGER NOT NULL,
                "Term" TEXT NOT NULL,
                "Revision" INTEGER NOT NULL,
                "EnrolledUnits100" INTEGER NOT NULL,
                "FailedUnits100" INTEGER NULL,
                "FailedSubjects" INTEGER NULL,
                "OfficiallyDroppedSubjects" INTEGER NULL,
                "StatusDuringTerm" INTEGER NOT NULL,
                "ConfirmedOutcome" INTEGER NOT NULL,
                "PriorWarning" INTEGER NOT NULL,
                "PriorProbation" INTEGER NOT NULL,
                "VerifiedOn" TEXT NOT NULL,
                "RegistrarReference" TEXT NOT NULL,
                "ChangeReason" TEXT NULL,
                "Withdrawn" INTEGER NOT NULL,
                "RecordedByUserId" TEXT NOT NULL,
                "RecordedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("StudentUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                FOREIGN KEY ("RecordedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                CHECK ("EnrolledUnits100" BETWEEN 1 AND 10000 AND
                    (("FailedUnits100" IS NULL AND "FailedSubjects" IS NULL) OR
                     ("FailedUnits100" IS NOT NULL AND "FailedSubjects" IS NOT NULL AND
                     "FailedUnits100" BETWEEN 0 AND "EnrolledUnits100" AND "FailedSubjects" BETWEEN 0 AND 100 AND
                     ("FailedUnits100" = 0 OR "FailedSubjects" > 0)))),
                CHECK ("Revision" > 0 AND (("Revision" = 1 AND "ChangeReason" IS NULL AND "Withdrawn" = 0)
                    OR ("Revision" > 1 AND "ChangeReason" IS NOT NULL))),
                CHECK ("StatusDuringTerm" BETWEEN 0 AND 4 AND "ConfirmedOutcome" BETWEEN 0 AND 4
                    AND "PriorWarning" BETWEEN 0 AND 2 AND "PriorProbation" BETWEEN 0 AND 2)
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_StudentAcademicTermSnapshots_StudentTermRevision"
                ON "StudentAcademicTermSnapshots" ("StudentUserId","StudentNumber","SchoolYearStart","Term","Revision");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_StudentAcademicTermSnapshots_RecordedByUserId"
                ON "StudentAcademicTermSnapshots" ("RecordedByUserId");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "StudentAcademicConsultations" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "ClassOfferingId" INTEGER NOT NULL,
                "EnrollmentId" INTEGER NOT NULL,
                "RecordedByUserId" TEXT NOT NULL,
                "OccurredOn" TEXT NOT NULL,
                "Action" TEXT NOT NULL,
                "FollowUp" TEXT NULL,
                "RecordedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("EnrollmentId","ClassOfferingId")
                    REFERENCES "Enrollments" ("EnrollmentId","ClassOfferingId") ON DELETE RESTRICT,
                FOREIGN KEY ("RecordedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_StudentAcademicConsultations_ClassOfferingId_EnrollmentId"
                ON "StudentAcademicConsultations" ("ClassOfferingId","EnrollmentId");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_StudentAcademicConsultations_RecordedByUserId"
                ON "StudentAcademicConsultations" ("RecordedByUserId");
            """);
        await db.StudentAcademicTermSnapshots.AsNoTracking().Take(1).ToListAsync();
        await db.StudentAcademicConsultations.AsNoTracking().Take(1).ToListAsync();

        // Existing published policies continue to use accumulated absences.
        await AddColumnIfMissingAsync(db, transaction, "AttendancePolicies",
            "CountingMethod", "INTEGER NOT NULL DEFAULT 0");



        // ==================================================
        // VERIFY UPDATED DATABASE STRUCTURE
        // ==================================================

        await db.TeacherProfiles
            .AsNoTracking()
            .OrderBy(t => t.Id)
            .Take(1)
            .ToListAsync();

        await db.DepartmentHeadAssignments
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Take(1)
            .ToListAsync();

        await db.CollegeSecretaryAssignments
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Take(1)
            .ToListAsync();


        await db.AcademicPrograms
            .AsNoTracking()
            .OrderBy(p => p.Id)
            .Take(1)
            .ToListAsync();

        await db.CurriculumVersions
            .AsNoTracking()
            .OrderBy(c => c.Id)
            .Take(1)
            .ToListAsync();

        await db.SubjectCatalogs
            .AsNoTracking()
            .OrderBy(s => s.SubjectCatalogId)
            .Take(1)
            .ToListAsync();

        await db.SubjectReviewHistories
            .AsNoTracking()
            .OrderBy(h => h.Id)
            .Take(1)
            .ToListAsync();

        await db.ClassOfferings
            .AsNoTracking()
            .OrderBy(c => c.ClassOfferingId)
            .Take(1)
            .ToListAsync();

        await db.GradingConfigurationRevisions
            .AsNoTracking()
            .OrderBy(r => r.Id)
            .Take(1)
            .ToListAsync();


        await db.ComponentItems
            .AsNoTracking()
            .OrderBy(i => i.ComponentItemId)
            .Take(1)
            .ToListAsync();


        await db.AttendancePolicies
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Take(1)
            .ToListAsync();

        await db.ClassAttendancePolicies
            .AsNoTracking()
            .OrderBy(a => a.ClassOfferingId)
            .Take(1)
            .ToListAsync();

        await db.ClassAttendancePolicyChanges
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Take(1)
            .ToListAsync();

        await db.AttendanceMeetings
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Take(1)
            .ToListAsync();

        await db.AttendanceRecords
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Take(1)
            .ToListAsync();

        await db.AttendanceCorrectionHistories
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .Take(1)
            .ToListAsync();


        // ==================================================
        // COMMIT DATABASE UPGRADE
        // ==================================================

        // Immutable enrollment-based Version 2 assessment evidence.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "AssessmentScoreRecords"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "ClassOfferingId" INTEGER NOT NULL,
                "EnrollmentId" INTEGER NOT NULL,
                "ComponentItemId" INTEGER NOT NULL,
                "GradingConfigurationRevisionId" INTEGER NOT NULL,
                "MaximumScore" TEXT NOT NULL,
                "DirectScore" TEXT NULL,
                "RubricScoresJson" TEXT NULL,
                "EffectiveDeadlineUtc" TEXT NULL,
                "SubmittedAtUtc" TEXT NULL,
                "EarnedPoints" TEXT NULL,
                "DaysLate" INTEGER NOT NULL,
                "DeductionPoints" TEXT NOT NULL,
                "Forfeited" INTEGER NOT NULL,
                "FinalRawScore" TEXT NOT NULL,
                "EncodedByUserId" TEXT NOT NULL,
                "EncodedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("EnrollmentId", "ClassOfferingId") REFERENCES "Enrollments" ("EnrollmentId", "ClassOfferingId") ON DELETE RESTRICT,
                FOREIGN KEY ("ComponentItemId") REFERENCES "ComponentItems" ("ComponentItemId") ON DELETE RESTRICT,
                FOREIGN KEY ("GradingConfigurationRevisionId") REFERENCES "GradingConfigurationRevisions" ("Id") ON DELETE RESTRICT,
                FOREIGN KEY ("EncodedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                CHECK ("DaysLate" >= 0),
                CHECK ("Forfeited" IN (0, 1))
            );
            """);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_AssessmentScoreRecords_ComponentItemId_EnrollmentId" ON "AssessmentScoreRecords" ("ComponentItemId", "EnrollmentId");
            """);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_AssessmentScoreRecords_ClassOfferingId_EnrollmentId" ON "AssessmentScoreRecords" ("ClassOfferingId", "EnrollmentId");
            """);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER IF NOT EXISTS "TR_AssessmentScoreRecords_NoUpdate"
            BEFORE UPDATE ON "AssessmentScoreRecords"
            BEGIN
                SELECT RAISE(ABORT, 'Assessment scores are immutable; use audited correction.');
            END;
            """);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER IF NOT EXISTS "TR_AssessmentScoreRecords_NoDelete"
            BEFORE DELETE ON "AssessmentScoreRecords"
            BEGIN
                SELECT RAISE(ABORT, 'Assessment scores cannot be deleted.');
            END;
            """);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER IF NOT EXISTS "TR_AssessmentScoreRecords_ClassMatch"
            BEFORE INSERT ON "AssessmentScoreRecords"
            WHEN NOT EXISTS (
                SELECT 1 FROM "ComponentItems" i
                JOIN "GradingComponents" c ON c."GradingComponentId" = i."GradingComponentId"
                JOIN "GradingConfigurationRevisions" r ON r."Id" = NEW."GradingConfigurationRevisionId"
                WHERE i."ComponentItemId" = NEW."ComponentItemId"
                  AND c."ClassOfferingId" = NEW."ClassOfferingId"
                  AND r."ClassOfferingId" = NEW."ClassOfferingId"
            )
            BEGIN
                SELECT RAISE(ABORT, 'Score class does not match the assessment and grading revision.');
            END;
            """);

        // Teacher corrections are additional immutable records; old scores and
        // their existing no-update/no-delete triggers remain intact.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "AssessmentScoreCorrections"
            (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "AssessmentScoreRecordId" INTEGER NOT NULL,
                "CorrectionNumber" INTEGER NOT NULL,
                "DirectScore" TEXT NULL,
                "RubricScoresJson" TEXT NULL,
                "SubmittedAtUtc" TEXT NULL,
                "EarnedPoints" TEXT NULL,
                "DaysLate" INTEGER NOT NULL,
                "DeductionPoints" TEXT NOT NULL,
                "Forfeited" INTEGER NOT NULL,
                "FinalRawScore" TEXT NOT NULL,
                "CorrectedByUserId" TEXT NOT NULL,
                "CorrectedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("AssessmentScoreRecordId") REFERENCES "AssessmentScoreRecords" ("Id") ON DELETE RESTRICT,
                FOREIGN KEY ("CorrectedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                CHECK ("CorrectionNumber" > 0),
                CHECK ("DaysLate" >= 0),
                CHECK ("Forfeited" IN (0, 1))
            );
            """);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_AssessmentScoreCorrections_AssessmentScoreRecordId_CorrectionNumber"
            ON "AssessmentScoreCorrections" ("AssessmentScoreRecordId", "CorrectionNumber");
            """);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER IF NOT EXISTS "TR_AssessmentScoreCorrections_NoUpdate"
            BEFORE UPDATE ON "AssessmentScoreCorrections"
            BEGIN
                SELECT RAISE(ABORT, 'Score correction history cannot be updated.');
            END;
            """);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER IF NOT EXISTS "TR_AssessmentScoreCorrections_NoDelete"
            BEFORE DELETE ON "AssessmentScoreCorrections"
            BEGIN
                SELECT RAISE(ABORT, 'Score correction history cannot be deleted.');
            END;
            """);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER IF NOT EXISTS "TR_AssessmentScoreCorrections_Sequence"
            BEFORE INSERT ON "AssessmentScoreCorrections"
            WHEN NEW."CorrectionNumber" <> (
                SELECT COALESCE(MAX(c."CorrectionNumber"), 0) + 1
                FROM "AssessmentScoreCorrections" c
                WHERE c."AssessmentScoreRecordId" = NEW."AssessmentScoreRecordId"
            ) OR EXISTS (
                SELECT 1 FROM "AssessmentScoreCorrections" c WHERE c."Id" = NEW."Id"
            )
            BEGIN
                SELECT RAISE(ABORT, 'Invalid or stale correction number.');
            END;
            """);

        // Teacher accomplishment notes and delivery mode are independent of attendance outcomes.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "FacultyMeetingReports" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "AttendanceMeetingId" INTEGER NOT NULL,
                "ClassOfferingId" INTEGER NOT NULL,
                "Revision" INTEGER NOT NULL,
                "Mode" INTEGER NOT NULL,
                "Accomplishment" TEXT NULL,
                "RecordedByUserId" TEXT NOT NULL,
                "RecordedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("AttendanceMeetingId","ClassOfferingId")
                    REFERENCES "AttendanceMeetings" ("Id","ClassOfferingId") ON DELETE RESTRICT,
                FOREIGN KEY ("RecordedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
                CHECK ("Mode" IN (1,2)), CHECK ("Revision" > 0)
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_FacultyMeetingReports_AttendanceMeetingId_Revision"
            ON "FacultyMeetingReports" ("AttendanceMeetingId","Revision");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_FacultyMeetingReports_ClassOfferingId"
            ON "FacultyMeetingReports" ("ClassOfferingId");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_FacultyMeetingReports_RecordedByUserId"
            ON "FacultyMeetingReports" ("RecordedByUserId");
            """);
        await db.FacultyMeetingReports.AsNoTracking().Take(1).ToListAsync();


        // Teacher-owned IPCR draft for each half-year.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "FacultyPerformancePlans" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "TeacherProfileId" INTEGER NOT NULL,
                "ReportingYear" INTEGER NOT NULL,
                "Half" INTEGER NOT NULL,
                "Revision" INTEGER NOT NULL,
                "CatalogVersion" TEXT NOT NULL,
                "TargetsJson" TEXT NOT NULL,
                "ProposedRaterName" TEXT NULL,
                "ProposedRaterPosition" TEXT NULL,
                "UpdatedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("TeacherProfileId") REFERENCES "TeacherProfiles" ("Id") ON DELETE RESTRICT,
                CHECK ("ReportingYear" BETWEEN 2000 AND 2099),
                CHECK ("Half" IN (1, 2)),
                CHECK ("Revision" > 0)
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_FacultyPerformancePlans_TeacherProfileId_ReportingYear_Half"
            ON "FacultyPerformancePlans" ("TeacherProfileId","ReportingYear","Half");
            """);
        await db.FacultyPerformancePlans.AsNoTracking().Take(1).ToListAsync();

        // Faculty IPCR accomplishment and additional-assignment drafts.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "FacultyPerformanceReviews" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "TeacherProfileId" INTEGER NOT NULL,
                "ReportingYear" INTEGER NOT NULL,
                "Half" INTEGER NOT NULL,
                "Revision" INTEGER NOT NULL,
                "DataJson" TEXT NOT NULL,
                "UpdatedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("TeacherProfileId") REFERENCES "TeacherProfiles" ("Id") ON DELETE RESTRICT,
                CHECK ("ReportingYear" BETWEEN 2000 AND 2099),
                CHECK ("Half" IN (1, 2)),
                CHECK ("Revision" > 0)
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_FacultyPerformanceReviews_TeacherProfileId_ReportingYear_Half"
            ON "FacultyPerformanceReviews" ("TeacherProfileId","ReportingYear","Half");
            """);
        await db.FacultyPerformanceReviews.AsNoTracking().Take(1).ToListAsync();

        // Faculty development plans and shared verified training directory.
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "FacultyDevelopmentPlans" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "TeacherProfileId" INTEGER NOT NULL,
                "PeriodStart" TEXT NOT NULL,
                "Revision" INTEGER NOT NULL CHECK ("Revision" > 0),
                "DataJson" TEXT NOT NULL,
                "UpdatedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("TeacherProfileId") REFERENCES "TeacherProfiles" ("Id") ON DELETE RESTRICT
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_FacultyDevelopmentPlans_TeacherProfileId_PeriodStart" ON "FacultyDevelopmentPlans" ("TeacherProfileId","PeriodStart");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "FacultyTrainingProviders" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "Name" TEXT NOT NULL,
                "Website" TEXT NOT NULL,
                "Specializations" TEXT NOT NULL,
                "IsActive" INTEGER NOT NULL,
                "SuggestedByTeacherProfileId" INTEGER NULL,
                "Revision" INTEGER NOT NULL CHECK ("Revision" > 0),
                "UpdatedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("SuggestedByTeacherProfileId") REFERENCES "TeacherProfiles" ("Id") ON DELETE RESTRICT
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_FacultyTrainingProviders_SuggestedByTeacherProfileId" ON "FacultyTrainingProviders" ("SuggestedByTeacherProfileId");
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "FacultyTrainingOpportunities" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
                "ProviderId" INTEGER NOT NULL,
                "Title" TEXT NOT NULL,
                "Tags" TEXT NOT NULL,
                "Delivery" TEXT NOT NULL,
                "Location" TEXT NOT NULL,
                "CostNote" TEXT NOT NULL,
                "CertificateNote" TEXT NOT NULL,
                "CpdNote" TEXT NOT NULL,
                "StartDate" TEXT NULL,
                "EndDate" TEXT NULL,
                "RegistrationDeadline" TEXT NULL,
                "SourceUrl" TEXT NOT NULL,
                "IsPublished" INTEGER NOT NULL,
                "VerifiedOn" TEXT NULL,
                "Revision" INTEGER NOT NULL CHECK ("Revision" > 0),
                "UpdatedAtUtc" TEXT NOT NULL,
                FOREIGN KEY ("ProviderId") REFERENCES "FacultyTrainingProviders" ("Id") ON DELETE RESTRICT
            );
            """);
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE INDEX IF NOT EXISTS "IX_FacultyTrainingOpportunities_ProviderId" ON "FacultyTrainingOpportunities" ("ProviderId");
            """);
        await db.FacultyDevelopmentPlans.AsNoTracking().Take(1).ToListAsync();
        await db.FacultyTrainingProviders.AsNoTracking().Take(1).ToListAsync();
        await db.FacultyTrainingOpportunities.AsNoTracking().Take(1).ToListAsync();

        await transaction.CommitAsync();

        Console.WriteLine(
            "SQLite V2 upgrade completed: TeacherProfiles verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: DepartmentHeadAssignments verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: CollegeSecretaryAssignments verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: AcademicPrograms verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: CurriculumVersions verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: SubjectCatalogs verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: SubjectReviewHistories verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: ClassOfferings verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: " +
            "GradingConfigurationRevisions verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: ComponentItems verified.");

        Console.WriteLine(
            "SQLite V2 upgrade completed: Attendance tables verified.");
    }


    // ==================================================
    // HELPER: ADD A COLUMN ONLY WHEN IT DOES NOT EXIST
    // ==================================================

    private static async Task AddColumnIfMissingAsync(
        ApplicationDbContext db,
        IDbContextTransaction transaction,
        string tableName,
        string columnName,
        string columnDefinition)
    {
        await using var command =
            db.Database.GetDbConnection().CreateCommand();

        command.Transaction =
            transaction.GetDbTransaction();

        command.CommandText =
            """
            SELECT COUNT(*)
            FROM pragma_table_info($tableName)
            WHERE name = $columnName;
            """;

        var tableParameter = command.CreateParameter();

        tableParameter.ParameterName = "$tableName";

        tableParameter.Value = tableName;

        command.Parameters.Add(tableParameter);

        var columnParameter = command.CreateParameter();

        columnParameter.ParameterName = "$columnName";

        columnParameter.Value = columnName;

        command.Parameters.Add(columnParameter);

        var result = await command.ExecuteScalarAsync();

        bool columnExists =
            Convert.ToInt64(result) > 0;

        if (columnExists)
        {
            return;
        }

        command.Parameters.Clear();

        // These values come exclusively from the fixed
        // internal schema definitions above.

        command.CommandText =
            $"ALTER TABLE \"{tableName}\" " +
            $"ADD COLUMN \"{columnName}\" " +
            $"{columnDefinition};";

        await command.ExecuteNonQueryAsync();

        Console.WriteLine(
            $"Column added: {tableName}.{columnName}");
    }
}
