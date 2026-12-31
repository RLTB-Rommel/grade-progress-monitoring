using System;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GradeProgressMonitoring.Services
{
    public static class FacultyIntroductionRegistration
    {
        // Independent, additive schema. SQL is compatible with SQLite and PostgreSQL.
        public static async Task InitializeFacultyIntroductionsAsync(this WebApplication app)
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS "FacultyIntroductions" (
                    "TeacherProfileId" INTEGER NOT NULL PRIMARY KEY,
                    "Revision" INTEGER NOT NULL CHECK ("Revision" > 0),
                    "DraftJson" TEXT NOT NULL,
                    "PublishedJson" TEXT NOT NULL DEFAULT '',
                    "UpdatedAtUtc" BIGINT NOT NULL,
                    "PublishedAtUtc" BIGINT NOT NULL DEFAULT 0,
                    FOREIGN KEY ("TeacherProfileId") REFERENCES "TeacherProfiles" ("Id") ON DELETE CASCADE
                );
                """);
        }
    }

    public sealed partial class TeacherAssessmentService
    {
        public sealed record FacultyIntroductionState(int Revision, bool IsPublished, FacultyIntroductionDraft Draft);
        public sealed record StudentInstructorIntroduction(
            string SubjectCode, string SubjectTitle, string InstructorName, string College,
            string Department, string Position, FacultyPublishedIntroduction? Published);

        private static async Task<int> RequireIntroductionTeacherAsync(
            ApplicationDbContext db, UserManager<ApplicationUser> users, ClaimsPrincipal actor, CancellationToken ct)
        {
            var userId = await RequireFacultyProfileActorAsync(actor, users);
            var teacherId = await ApprovedFacultyProfiles(db, userId)
                .Select(t => (int?)t.Id).SingleOrDefaultAsync(ct);
            return teacherId ?? throw new UnauthorizedAccessException("An approved teacher profile is required.");
        }

        public async Task<FacultyIntroductionState> GetMyIntroductionAsync(ClaimsPrincipal actor, CancellationToken ct = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var teacherId = await RequireIntroductionTeacherAsync(db, users, actor, ct);
            return await ReadIntroductionDraftAsync(db, teacherId, ct);
        }

        public async Task<FacultyIntroductionState> SaveMyIntroductionAsync(
            ClaimsPrincipal actor, FacultyIntroductionDraft input, int expectedRevision, bool publish, CancellationToken ct = default)
        {
            if (expectedRevision < 0) throw new InvalidOperationException("Invalid introduction revision.");
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var teacherId = await RequireIntroductionTeacherAsync(db, users, actor, ct);
            var draft = FacultyIntroductionText.Validate(input, publish);
            var json = JsonSerializer.Serialize(draft);
            var published = publish ? JsonSerializer.Serialize(new FacultyPublishedIntroduction(
                draft.Article, draft.PhotoBase64, draft.PhotoCaption)) : "";
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            // Atomic optimistic concurrency: only the teacher's own row can change.
            int rows;
            if (expectedRevision == 0)
            {
                rows = await IntroCommandAsync(db, """
                    INSERT INTO "FacultyIntroductions"
                        ("TeacherProfileId","Revision","DraftJson","PublishedJson","UpdatedAtUtc","PublishedAtUtc")
                    VALUES (@teacher,1,@draft,@published,@now,@publishedAt)
                    ON CONFLICT ("TeacherProfileId") DO NOTHING
                    """, (c, token) => c.ExecuteNonQueryAsync(token), ct,
                    ("teacher", teacherId), ("draft", json), ("published", published), ("now", now),
                    ("publishedAt", publish ? now : 0L));
            }
            else if (publish)
            {
                rows = await IntroCommandAsync(db, """
                    UPDATE "FacultyIntroductions"
                    SET "DraftJson"=@draft,"PublishedJson"=@published,"UpdatedAtUtc"=@now,
                        "PublishedAtUtc"=@now,"Revision"="Revision"+1
                    WHERE "TeacherProfileId"=@teacher AND "Revision"=@expected
                    """, (c, token) => c.ExecuteNonQueryAsync(token), ct,
                    ("teacher", teacherId), ("expected", expectedRevision), ("draft", json), ("published", published), ("now", now));
            }
            else
            {
                // Saving a private draft does not alter the already published article.
                rows = await IntroCommandAsync(db, """
                    UPDATE "FacultyIntroductions"
                    SET "DraftJson"=@draft,"UpdatedAtUtc"=@now,"Revision"="Revision"+1
                    WHERE "TeacherProfileId"=@teacher AND "Revision"=@expected
                    """, (c, token) => c.ExecuteNonQueryAsync(token), ct,
                    ("teacher", teacherId), ("expected", expectedRevision), ("draft", json), ("now", now));
            }
            if (rows != 1)
                throw new InvalidOperationException("Your introduction was changed in another session. Reload before saving again.");
            return await ReadIntroductionDraftAsync(db, teacherId, ct);
        }

        public async Task<FacultyIntroductionState> UnpublishMyIntroductionAsync(
            ClaimsPrincipal actor, int expectedRevision, CancellationToken ct = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var teacherId = await RequireIntroductionTeacherAsync(db, users, actor, ct);
            var rows = await IntroCommandAsync(db, """
                UPDATE "FacultyIntroductions"
                SET "PublishedJson"='', "PublishedAtUtc"=0, "Revision"="Revision"+1,
                    "UpdatedAtUtc"=@now
                WHERE "TeacherProfileId"=@teacher AND "Revision"=@expected
                """, (c, token) => c.ExecuteNonQueryAsync(token), ct,
                ("teacher", teacherId), ("expected", expectedRevision), ("now", DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            if (rows != 1) throw new InvalidOperationException("Your introduction was changed in another session. Reload before unpublishing.");
            return await ReadIntroductionDraftAsync(db, teacherId, ct);
        }

        private static Task<FacultyIntroductionState> ReadIntroductionDraftAsync(ApplicationDbContext db, int teacherId, CancellationToken ct) =>
            IntroCommandAsync(db, """
                SELECT "Revision","DraftJson",CASE WHEN "PublishedJson"='' THEN 0 ELSE 1 END
                FROM "FacultyIntroductions" WHERE "TeacherProfileId"=@teacher
                """, async (c, token) =>
                {
                    await using var r = await c.ExecuteReaderAsync(token);
                    if (!await r.ReadAsync(token)) return new FacultyIntroductionState(0, false, new FacultyIntroductionDraft());
                    var draft = JsonSerializer.Deserialize<FacultyIntroductionDraft>(r.GetString(1))
                        ?? throw new InvalidOperationException("The saved introduction could not be read.");
                    return new FacultyIntroductionState(r.GetInt32(0), r.GetInt32(2) == 1, draft);
                }, ct, ("teacher", teacherId));

        public async Task<StudentInstructorIntroduction> GetStudentInstructorIntroductionAsync(
            ClaimsPrincipal actor, int classOfferingId, CancellationToken ct = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var userId = actor.FindFirstValue(ClaimTypes.NameIdentifier);
            if (actor.Identity?.IsAuthenticated != true || !actor.IsInRole("Student") || string.IsNullOrWhiteSpace(userId))
                throw new UnauthorizedAccessException();
            var account = await users.FindByIdAsync(userId);
            if (account is null || !await users.IsInRoleAsync(account, "Student") ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(account)))
                throw new UnauthorizedAccessException();

            // Same enrollment ownership relation used by MySubjects. The caller
            // supplies a class offering ID, never a teacher ID or a student ID.
            var subject = await db.ClassOfferings.AsNoTracking()
                .Where(o => o.ClassOfferingId == classOfferingId &&
                    db.Enrollments.Any(e => e.ClassOfferingId == o.ClassOfferingId && e.StudentUserId == userId))
                .Select(o => new
                {
                    o.SubjectCode, o.SubjectTitle,
                    TeacherId = EF.Property<int?>(o, "TeacherProfileId")
                }).SingleOrDefaultAsync(ct);
            if (subject is null) throw new UnauthorizedAccessException();
            var unavailable = new StudentInstructorIntroduction(subject.SubjectCode, subject.SubjectTitle, "", "", "", "", null);
            if (subject.TeacherId is null) return unavailable;

            var teacher = await db.TeacherProfiles.AsNoTracking()
                .Where(t => t.Id == subject.TeacherId.Value && t.ApprovalStatus == TeacherApprovalStatus.Approved &&
                    t.Department.IsActive && t.Department.College.IsActive)
                .Select(t => new
                {
                    t.Id, t.UserId, t.FullName, Department = t.Department.Name, College = t.Department.College.Name,
                    Position = EF.Property<string?>(t, "FacultyPosition")
                }).SingleOrDefaultAsync(ct);
            if (teacher is null) return unavailable;
            var teacherAccount = await users.FindByIdAsync(teacher.UserId);
            if (teacherAccount is null || !await users.IsInRoleAsync(teacherAccount, "Teacher") ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(teacherAccount)))
                return unavailable;

            // Only retrieve the published snapshot. No private fields are returned.
            var published = await IntroCommandAsync<FacultyPublishedIntroduction?>(db, """
                SELECT "PublishedJson" FROM "FacultyIntroductions"
                WHERE "TeacherProfileId"=@teacher AND "PublishedJson"<>''
                """, async (c, token) =>
                {
                    var json = await c.ExecuteScalarAsync(token) as string;
                    return string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<FacultyPublishedIntroduction>(json);
                }, ct, ("teacher", teacher.Id));
            return new StudentInstructorIntroduction(subject.SubjectCode, subject.SubjectTitle, teacher.FullName,
                teacher.College, teacher.Department, teacher.Position ?? "", published);
        }

        private static async Task<T> IntroCommandAsync<T>(ApplicationDbContext db, string sql,
            Func<DbCommand, CancellationToken, Task<T>> action, CancellationToken ct,
            params (string Name, object Value)[] parameters)
        {
            var connection = db.Database.GetDbConnection();
            var opened = connection.State != ConnectionState.Open;
            if (opened) await db.Database.OpenConnectionAsync(ct);
            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = sql;
                foreach (var (name, value) in parameters)
                {
                    var parameter = command.CreateParameter();
                    parameter.ParameterName = "@" + name;
                    parameter.Value = value;
                    command.Parameters.Add(parameter);
                }
                return await action(command, ct);
            }
            finally
            {
                if (opened) await db.Database.CloseConnectionAsync();
            }
        }
    }
}
