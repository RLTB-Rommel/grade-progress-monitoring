using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace GradeProgressMonitoring.Services;

public static class StudentAcademicProfileRegistration
{
    public static IServiceCollection AddStudentAcademicProfiles(this IServiceCollection services)
    {
        services.AddScoped<StudentAcademicProfileService>();
        return services;
    }

    public static async Task InitializeStudentAcademicProfilesAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<StudentAcademicProfileService>()
            .InitializeAsync();
    }
}

// Independent, student-reported profile history. Do not overwrite StudentProfile,
// AspNetUsers, enrollments, or official residency snapshots.
public sealed class StudentAcademicProfileService(IServiceScopeFactory scopeFactory)
{
    public static IReadOnlyList<string> Terms { get; } = Array.AsReadOnly(new[]
    {
        "1st Semester", "2nd Semester", "3rd Semester", "4th Semester", "Summer", "Not sure"
    });
    public static IReadOnlyList<string> EnrollmentStatuses { get; } =
        Array.AsReadOnly(new[] { "Regular", "Irregular", "Not classified / not sure" });
    public static IReadOnlyList<string> EntryRoutes { get; } =
        Array.AsReadOnly(new[] { "First-year entrant", "Transferee", "Other", "Not sure" });
    public static IReadOnlyList<string> YesNoUnknown { get; } =
        Array.AsReadOnly(new[] { "Yes", "No", "Not sure" });

    public static DateOnly PhilippineToday =>
        DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime);

    public static string NormalizeStudentNumber(string? number) =>
        (number ?? "").Trim().ToUpperInvariant();

    private static string ProgramLabel(string code, string name, string department, string college) =>
        $"{code} — {name} ({department}, {college})";

    public static string FormatSchoolYear(int year) => $"{year}-{year + 1}";
    public static string FormatLevel(int level) => level == 0 ? "Not classified / not sure" : $"Year {level}";
    public static string FormatPhilippineTime(DateTimeOffset utc) =>
        utc.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd hh:mm tt", CultureInfo.InvariantCulture);

    public async Task InitializeAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        // SQLite and PostgreSQL-compatible schema, idempotent. No existing table altered.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "StudentAcademicProfileSubmissions" (
                "StudentUserId" TEXT NOT NULL,
                "StudentNumber" TEXT NOT NULL,
                "Revision" INTEGER NOT NULL CHECK ("Revision" >= 1),
                "ProgramId" INTEGER,
                "ProgramLabel" TEXT NOT NULL,
                "OtherProgram" TEXT,
                "FirstAdmissionYear" INTEGER NOT NULL CHECK ("FirstAdmissionYear" BETWEEN 1900 AND 2100),
                "FirstAdmissionTerm" TEXT NOT NULL,
                "FirstAdmissionDate" TEXT,
                "CurrentSchoolYear" INTEGER NOT NULL CHECK ("CurrentSchoolYear" BETWEEN 1900 AND 2100),
                "CurrentTerm" TEXT NOT NULL,
                "YearLevel" INTEGER NOT NULL CHECK ("YearLevel" BETWEEN 0 AND 20),
                "EnrollmentStatus" TEXT NOT NULL,
                "EntryRoute" TEXT NOT NULL,
                "ShiftedProgram" TEXT NOT NULL,
                "InterruptedStudies" TEXT NOT NULL,
                "OutstandingFailedSubjects" INTEGER CHECK ("OutstandingFailedSubjects" BETWEEN 0 AND 1000),
                "SubmittedAtUtc" BIGINT NOT NULL,
                PRIMARY KEY ("StudentUserId", "StudentNumber", "Revision"),
                CHECK ("CurrentSchoolYear" >= "FirstAdmissionYear"),
                CHECK (("ProgramId" IS NULL AND "OtherProgram" IS NOT NULL) OR
                       ("ProgramId" IS NOT NULL AND "OtherProgram" IS NULL))
            )
            """);
        await db.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_StudentAcademicProfileSubmissions_Number"
            ON "StudentAcademicProfileSubmissions" ("StudentNumber")
            """);
    }

    public async Task<StudentAcademicProfileView> ReadOwnAsync(ClaimsPrincipal actor, CancellationToken ct = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var account = await RequireRoleAsync(actor, users, "Student");
        var resolved = await ResolveStudentAsync(db, account, ct);
        if (resolved.Identity is null)
            return new(null, null, [], resolved.Message);

        var identity = resolved.Identity;
        var latest = (await ReadHistoryAsync(db, identity, 1, ct)).SingleOrDefault();
        var catalog = await db.AcademicPrograms.AsNoTracking()
            .OrderBy(p => p.Code).ThenBy(p => p.Name).ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.Code, p.Name, p.IsActive, Department = p.Department.Name, College = p.Department.College.Name })
            .ToListAsync(ct);
        var programs = catalog.Select(p =>
            new StudentAcademicProgramChoice(p.Id, ProgramLabel(p.Code, p.Name, p.Department, p.College), p.IsActive)).ToList();
        return new(identity, latest, programs, null);
    }

    public async Task<StudentAcademicProfileSubmission> SaveOwnAsync(
        ClaimsPrincipal actor, StudentAcademicProfileInput input,
        string expectedStudentNumber, int expectedRevision, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        Validate(input);
        if (expectedRevision < 0) throw new StudentAcademicProfileException("Refresh your profile before submitting.");

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var account = await RequireRoleAsync(actor, users, "Student");
        var resolved = await ResolveStudentAsync(db, account, ct);
        var identity = resolved.Identity ?? throw new StudentAcademicProfileException(resolved.Message ?? "The linked student identity is unavailable.");
        if (!string.Equals(identity.StudentNumber, expectedStudentNumber, StringComparison.Ordinal))
            throw new StudentAcademicProfileException("Your roster link changed. Refresh the page before submitting.");

        var latest = (await ReadHistoryAsync(db, identity, 1, ct)).SingleOrDefault();
        if ((latest?.Revision ?? 0) != expectedRevision)
            throw new StudentAcademicProfileException("Your profile was updated in another session. Refresh before submitting again.");

        int? programId = input.ProgramId == 0 ? null : input.ProgramId;
        string? other = programId is null ? input.OtherProgram!.Trim() : null;
        string label;
        if (programId is int id)
        {
            var program = await db.AcademicPrograms.AsNoTracking()
                .Where(p => p.Id == id)
                .Select(p => new { p.Code, p.Name, Department = p.Department.Name, College = p.Department.College.Name })
                .SingleOrDefaultAsync(ct);
            if (program is null)
                throw new StudentAcademicProfileException("That program is no longer in the catalog. Refresh and select the correct program or Other.");
            label = ProgramLabel(program.Code, program.Name, program.Department, program.College);
        }
        else label = other!;

        var row = new StudentAcademicProfileSubmission(
            checked(expectedRevision + 1), programId, label, other,
            input.FirstAdmissionYear!.Value, input.FirstAdmissionTerm, input.FirstAdmissionDate,
            input.CurrentSchoolYear!.Value, input.CurrentTerm, input.YearLevel!.Value,
            input.EnrollmentStatus, input.EntryRoute, input.ShiftedProgram,
            input.InterruptedStudies, input.OutstandingFailedSubjects, DateTimeOffset.UtcNow);

        await WithCommandAsync(db, """
            INSERT INTO "StudentAcademicProfileSubmissions" (
                "StudentUserId","StudentNumber","Revision","ProgramId","ProgramLabel","OtherProgram",
                "FirstAdmissionYear","FirstAdmissionTerm","FirstAdmissionDate","CurrentSchoolYear",
                "CurrentTerm","YearLevel","EnrollmentStatus","EntryRoute","ShiftedProgram",
                "InterruptedStudies","OutstandingFailedSubjects","SubmittedAtUtc"
            ) VALUES (
                @user,@number,@revision,@program,@label,@other,@entryYear,@entryTerm,@entryDate,
                @currentYear,@currentTerm,@level,@status,@route,@shifted,@interrupted,@failed,@time
            )
            """, c => c.ExecuteNonQueryAsync(ct),
            ("user", identity.StudentUserId, DbType.String),
            ("number", identity.StudentNumber, DbType.String),
            ("revision", row.Revision, DbType.Int32),
            ("program", row.ProgramId, DbType.Int32),
            ("label", row.ProgramLabel, DbType.String),
            ("other", row.OtherProgram, DbType.String),
            ("entryYear", row.FirstAdmissionYear, DbType.Int32),
            ("entryTerm", row.FirstAdmissionTerm, DbType.String),
            ("entryDate", row.FirstAdmissionDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), DbType.String),
            ("currentYear", row.CurrentSchoolYear, DbType.Int32),
            ("currentTerm", row.CurrentTerm, DbType.String),
            ("level", row.YearLevel, DbType.Int32),
            ("status", row.EnrollmentStatus, DbType.String),
            ("route", row.EntryRoute, DbType.String),
            ("shifted", row.ShiftedProgram, DbType.String),
            ("interrupted", row.InterruptedStudies, DbType.String),
            ("failed", row.OutstandingFailedSubjects, DbType.Int32),
            ("time", row.SubmittedAtUtc.ToUnixTimeSeconds(), DbType.Int64));
        await tx.CommitAsync(ct);
        return row;
    }

    // Exact-number, Admin-only lookup. Never discloses other profiles to students or teachers.
    public async Task<StudentAcademicProfileAdminView> FindForAdminAsync(
        ClaimsPrincipal actor, string studentNumber, CancellationToken ct = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await RequireRoleAsync(actor, users, "Admin");

        var number = NormalizeStudentNumber(studentNumber);
        if (number.Length is 0 or > 100)
            throw new StudentAcademicProfileException("Enter the exact institutional student number.");

        var ids = await db.Enrollments.AsNoTracking()
            .Where(e => e.StudentNo != null && e.StudentNo.Trim().ToUpper() == number &&
                        e.StudentUserId != null && e.StudentUserId != "")
            .Select(e => e.StudentUserId).Distinct().Take(2).ToListAsync(ct);
        if (ids.Count != 1)
            throw new StudentAcademicProfileException(ids.Count == 0
                ? "No linked student was found. The student must claim an enrollment first."
                : "Conflicting student account links. Resolve the roster links before reviewing the profile.");
        var account = await users.FindByIdAsync(ids[0]!);
        if (account is null || !await users.IsInRoleAsync(account, "Student"))
            throw new StudentAcademicProfileException("The linked account is not an active student role.");

        var result = await ResolveStudentAsync(db, account, ct);
        var identity = result.Identity ?? throw new StudentAcademicProfileException(result.Message ?? "The linked student identity is unavailable.");
        if (identity.StudentNumber != number)
            throw new StudentAcademicProfileException("Roster identity changed. Search again.");
        var history = await ReadHistoryAsync(db, identity, 50, ct);
        return new(identity, history);
    }

    private static void Validate(StudentAcademicProfileInput input)
    {
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(input, new ValidationContext(input), errors, true))
            throw new StudentAcademicProfileException(errors[0].ErrorMessage ?? "Check the profile fields.");
        var year = PhilippineToday.Year;
        if (input.ProgramId < 0 ||
            (input.ProgramId == 0 && string.IsNullOrWhiteSpace(input.OtherProgram)))
            throw new StudentAcademicProfileException("If your program is not listed, enter its name.");
        if (input.FirstAdmissionYear > year || input.CurrentSchoolYear > year ||
            input.CurrentSchoolYear < input.FirstAdmissionYear)
            throw new StudentAcademicProfileException("Check the first admission and current school years.");
        if (input.FirstAdmissionDate is DateOnly date &&
            (date > PhilippineToday ||
             date.Year < input.FirstAdmissionYear!.Value ||
             date.Year > input.FirstAdmissionYear.Value + 1))
            throw new StudentAcademicProfileException("The optional admission date must be within the selected first school year and must not be in the future.");
        if (!Terms.Contains(input.FirstAdmissionTerm) || !Terms.Contains(input.CurrentTerm) ||
            !EnrollmentStatuses.Contains(input.EnrollmentStatus) || !EntryRoutes.Contains(input.EntryRoute) ||
            !YesNoUnknown.Contains(input.ShiftedProgram) || !YesNoUnknown.Contains(input.InterruptedStudies))
            throw new StudentAcademicProfileException("Choose a valid option from each dropdown.");
        if (!input.Acknowledged)
            throw new StudentAcademicProfileException("Confirm that this is your own self-reported academic information.");
    }

    private static async Task<ApplicationUser> RequireRoleAsync(
        ClaimsPrincipal actor, UserManager<ApplicationUser> users, string role)
    {
        if (actor.Identity?.IsAuthenticated != true || !actor.IsInRole(role))
            throw new UnauthorizedAccessException("This account cannot access the requested profile.");
        var id = users.GetUserId(actor);
        if (string.IsNullOrWhiteSpace(id))
            throw new UnauthorizedAccessException("Sign in again.");
        var user = await users.FindByIdAsync(id);
        if (user is null || !await users.IsInRoleAsync(user, role) ||
            (users.SupportsUserLockout && await users.IsLockedOutAsync(user)))
            throw new UnauthorizedAccessException("Account access is no longer active.");
        return user;
    }

    private sealed record IdentityResult(StudentAcademicProfileIdentity? Identity, string? Message);

    private static async Task<IdentityResult> ResolveStudentAsync(
        ApplicationDbContext db, ApplicationUser account, CancellationToken ct)
    {
        var roster = await db.Enrollments.AsNoTracking()
            .Where(e => e.StudentUserId == account.Id)
            .Select(e => new { e.StudentNo, e.StudentName, e.Section, e.ClassOfferingId })
            .ToListAsync(ct);
        if (roster.Count == 0)
            return new(null, "Claim at least one class enrollment to link your official roster identity before creating a profile.");

        var numbers = roster.Select(r => NormalizeStudentNumber(r.StudentNo)).Distinct().ToList();
        if (numbers.Count != 1 || numbers[0].Length is 0 or > 100)
            return new(null, "Your linked roster records have inconsistent student numbers. Ask the administrator to resolve the links.");
        var number = numbers[0];
        // Refuse conflicting links rather than merging self-reports with the wrong student.
        var conflict = await db.Enrollments.AsNoTracking().AnyAsync(e =>
            e.StudentNo != null && e.StudentNo.Trim().ToUpper() == number &&
            e.StudentUserId != null && e.StudentUserId != "" && e.StudentUserId != account.Id, ct);
        if (conflict)
            return new(null, "This student number is linked to multiple accounts. Ask the administrator to resolve the links.");

        var names = roster.Select(e => (e.StudentName ?? "").Trim())
            .Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s);
        var sections = roster.Select(e => (e.Section ?? "").Trim())
            .Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s);
        var rosterName = string.Join(" / ", names);
        var rosterSections = string.Join(" / ", sections);
        return new(new(account.Id, number,
            rosterName.Length == 0 ? "(Roster name not recorded)" : rosterName,
            rosterSections.Length == 0 ? "(Section not recorded)" : rosterSections,
            account.Email ?? "(Email not recorded)",
            roster.Select(e => e.ClassOfferingId).Distinct().Count()), null);
    }

    private static Task<List<StudentAcademicProfileSubmission>> ReadHistoryAsync(
        ApplicationDbContext db, StudentAcademicProfileIdentity identity, int limit, CancellationToken ct)
    {
        return WithCommandAsync(db, """
            SELECT "Revision","ProgramId","ProgramLabel","OtherProgram",
                   "FirstAdmissionYear","FirstAdmissionTerm","FirstAdmissionDate",
                   "CurrentSchoolYear","CurrentTerm","YearLevel","EnrollmentStatus",
                   "EntryRoute","ShiftedProgram","InterruptedStudies","OutstandingFailedSubjects","SubmittedAtUtc"
            FROM "StudentAcademicProfileSubmissions"
            WHERE "StudentUserId" = @user AND "StudentNumber" = @number
            ORDER BY "Revision" DESC LIMIT @limit
            """, async c =>
        {
            var rows = new List<StudentAcademicProfileSubmission>();
            await using var reader = await c.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new(
                    reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt32(1),
                    reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.GetInt32(4), reader.GetString(5),
                    reader.IsDBNull(6) ? null : DateOnly.ParseExact(reader.GetString(6), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    reader.GetInt32(7), reader.GetString(8), reader.GetInt32(9),
                    reader.GetString(10), reader.GetString(11), reader.GetString(12),
                    reader.GetString(13), reader.IsDBNull(14) ? null : reader.GetInt32(14),
                    DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(15))));
            }
            return rows;
        }, ("user", identity.StudentUserId, DbType.String),
           ("number", identity.StudentNumber, DbType.String),
           ("limit", limit, DbType.Int32));
    }

    private static async Task<T> WithCommandAsync<T>(
        ApplicationDbContext db, string sql, Func<DbCommand, Task<T>> action,
        params (string Name, object? Value, DbType Type)[] parameters)
    {
        var connection = db.Database.GetDbConnection();
        bool opened = connection.State != ConnectionState.Open;
        if (opened) await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            foreach (var (name, value, type) in parameters)
            {
                var p = command.CreateParameter();
                p.ParameterName = "@" + name;
                p.DbType = type;
                p.Value = value ?? DBNull.Value;
                command.Parameters.Add(p);
            }
            return await action(command);
        }
        finally
        {
            if (opened) await db.Database.CloseConnectionAsync();
        }
    }
}
