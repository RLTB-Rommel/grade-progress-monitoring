using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GradeProgressMonitoring.Services
{
    public sealed partial class TeacherAssessmentService
    {
        // Server stores the catalog measure with the commitment so a saved target
        // remains interpretable when the institutional catalog later changes.
        public sealed record PerformanceTarget(string GroupId, string IndicatorId, string Dimension, string Measure, string Commitment);
        public sealed record PerformanceTargetInput(string IndicatorId, string Commitment);
        public sealed record PerformanceDraft(FacultyProfileInfo Profile, int Year, int Half, int Revision,
            string CatalogVersion, string? RaterName, string? RaterPosition, IReadOnlyList<PerformanceTarget> Targets);

        private static void CheckPerformancePeriod(int year, int half)
        {
            if (year < 2000 || year > 2099 || half is not (1 or 2))
                throw new InvalidOperationException("Select a valid reporting year and half-year.");
        }

        private static string? CleanPerformanceValue(string? value, int maximum, bool multiline)
        {
            var clean = value?.Trim();
            if (string.IsNullOrWhiteSpace(clean)) return null;
            if (clean.Length > maximum || clean.Any(c => char.IsControl(c) && !(multiline && (c is '\n' or '\r' or '\t'))))
                throw new InvalidOperationException($"Text must be no longer than {maximum} characters and contain only valid text.");
            return clean;
        }

        private static List<PerformanceTarget> ValidatePerformanceTargets(IReadOnlyList<PerformanceTargetInput> entries)
        {
            var definitions = FacultyPerformanceCatalog.Groups.SelectMany(g => g.Indicators.Select(i =>
                new { Group = g.Id, i.Id, i.Dimension, i.Measure })).ToDictionary(x => x.Id, StringComparer.Ordinal);
            var otherGroups = FacultyPerformanceCatalog.Groups.Select(g => g.Id + "-OTHER").ToHashSet(StringComparer.Ordinal);
            if (entries.Count > definitions.Count + otherGroups.Count)
                throw new InvalidOperationException("Too many performance targets.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<PerformanceTarget>();
            foreach (var entry in entries)
            {
                if (entry is null || string.IsNullOrWhiteSpace(entry.IndicatorId) || !seen.Add(entry.IndicatorId))
                    throw new InvalidOperationException("Invalid or duplicate target indicator.");
                var commitment = CleanPerformanceValue(entry.Commitment, 750, true);
                if (commitment is null) throw new InvalidOperationException("Enter a target for every selected indicator.");
                if (definitions.TryGetValue(entry.IndicatorId, out var d))
                    list.Add(new PerformanceTarget(d.Group, d.Id, d.Dimension, d.Measure, commitment));
                else if (otherGroups.Contains(entry.IndicatorId))
                    list.Add(new PerformanceTarget(entry.IndicatorId.Substring(0,1), entry.IndicatorId, "",
                        "Additional proposed commitment; confirm applicable measure with reviewer.", commitment));
                else throw new InvalidOperationException("An unrecognized reference indicator was selected.");
            }
            return list;
        }

        private static async Task<(int Id, FacultyProfileInfo Profile)> ReadPerformanceTeacherAsync(
            ApplicationDbContext db, string userId, CancellationToken ct)
        {
            var teacher = await ApprovedFacultyProfiles(db, userId).AsNoTracking()
                .Select(t => new { t.Id, t.FullName, College = t.Department.College.Name, Department = t.Department.Name,
                    Position = EF.Property<string?>(t, "FacultyPosition") }).SingleOrDefaultAsync(ct);
            if (teacher is null) throw new UnauthorizedAccessException("An approved teacher profile is required.");
            return (teacher.Id, new FacultyProfileInfo(teacher.FullName, teacher.College, teacher.Department, teacher.Position));
        }

        public async Task<PerformanceDraft> GetPerformanceDraftAsync(ClaimsPrincipal actor, int year, int half,
            CancellationToken ct = default)
        {
            CheckPerformancePeriod(year, half);
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var userId = await RequireFacultyProfileActorAsync(actor, users);
            var teacher = await ReadPerformanceTeacherAsync(db, userId, ct);
            var plan = await db.FacultyPerformancePlans.AsNoTracking().SingleOrDefaultAsync(p =>
                p.TeacherProfileId == teacher.Id && p.ReportingYear == year && p.Half == half, ct);
            if (plan is null)
                return new PerformanceDraft(teacher.Profile, year, half, 0, FacultyPerformanceCatalog.Version, null, null, Array.Empty<PerformanceTarget>());
            var targets = JsonSerializer.Deserialize<List<PerformanceTarget>>(plan.TargetsJson)
                ?? throw new InvalidOperationException("Saved targets could not be read.");
            return new PerformanceDraft(teacher.Profile, year, half, plan.Revision, plan.CatalogVersion,
                plan.ProposedRaterName, plan.ProposedRaterPosition, targets);
        }

        public async Task<PerformanceDraft> SavePerformanceDraftAsync(ClaimsPrincipal actor, int year, int half, int expectedRevision,
            string? raterName, string? raterPosition, IReadOnlyList<PerformanceTargetInput> entries, CancellationToken ct = default)
        {
            CheckPerformancePeriod(year, half);
            var targets = ValidatePerformanceTargets(entries);
            raterName = CleanPerformanceValue(raterName, 150, false);
            raterPosition = CleanPerformanceValue(raterPosition, 150, false);
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var userId = await RequireFacultyProfileActorAsync(actor, users);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var teacher = await ReadPerformanceTeacherAsync(db, userId, ct);
            var plan = await db.FacultyPerformancePlans.SingleOrDefaultAsync(p =>
                p.TeacherProfileId == teacher.Id && p.ReportingYear == year && p.Half == half, ct);
            if ((plan?.Revision ?? 0) != expectedRevision)
                throw new InvalidOperationException("This draft changed in another session. Reload before saving.");
            if (plan is not null && plan.CatalogVersion != FacultyPerformanceCatalog.Version)
                throw new InvalidOperationException("This plan uses an earlier catalog. Obtain a reviewed catalog migration before changing its targets.");
            if (plan is null)
            {
                plan = new FacultyPerformancePlan { TeacherProfileId = teacher.Id, ReportingYear = year, Half = half,
                    CatalogVersion = FacultyPerformanceCatalog.Version };
                db.FacultyPerformancePlans.Add(plan);
            }
            plan.TargetsJson = JsonSerializer.Serialize(targets);
            plan.ProposedRaterName = raterName;
            plan.ProposedRaterPosition = raterPosition;
            plan.Revision++;
            plan.UpdatedAtUtc = DateTime.UtcNow;
            try
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                throw new InvalidOperationException("The draft could not be saved. Reload the period and try again.", ex);
            }
            return new PerformanceDraft(teacher.Profile, year, half, plan.Revision, plan.CatalogVersion,
                plan.ProposedRaterName, plan.ProposedRaterPosition, targets);
        }
    }
}
