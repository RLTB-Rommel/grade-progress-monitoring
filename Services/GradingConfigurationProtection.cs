using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.EntityFrameworkCore;

namespace GradeProgressMonitoring.Services
{
    // Shared server-side protection for draft, submission, review and activation.
    // Call write checks inside the existing serializable workflow transaction.
    internal static class GradingConfigurationProtection
    {
        internal sealed record Assessment(
            IReadOnlyList<string> Violations,
            bool HasGradingEvidence)
        {
            public void ThrowIfProhibited()
            {
                if (Violations.Count != 0)
                    throw new InvalidOperationException(
                        "Configuration change prohibited: " +
                        string.Join(" ", Violations));
            }
        }

        internal static async Task<Assessment> AssessAsync(
            ApplicationDbContext db,
            int classOfferingId,
            GradingConfigurationDefinition proposal,
            CancellationToken cancellationToken)
        {
            // A persisted row counts as evidence even if the score is zero
            // or has been cleared. Do not count only non-null/positive scores.
            var items = db.ComponentItems.AsNoTracking()
                .Where(i => i.GradingComponent != null &&
                    i.GradingComponent.ClassOfferingId == classOfferingId);

            var scoreTypes = await (
                from item in items
                join score in db.ScoreEntries.AsNoTracking()
                    on item.ComponentItemId equals score.ComponentItemId
                select item.GradingComponent!.ComponentType)
                .Distinct().ToListAsync(cancellationToken);

            var labTypes = await (
                from item in items
                join submission in db.LabActivitySubmissions.AsNoTracking()
                    on item.ComponentItemId equals submission.ComponentItemId
                select item.GradingComponent!.ComponentType)
                .Distinct().ToListAsync(cancellationToken);

            var protectedTypes = new HashSet<ComponentType>(scoreTypes);
            protectedTypes.UnionWith(labTypes);
            var v2Types = await (
                from item in items
                join score in db.AssessmentScoreRecords.AsNoTracking()
                    on item.ComponentItemId equals score.ComponentItemId
                select item.GradingComponent!.ComponentType)
                .Distinct().ToListAsync(cancellationToken);
            protectedTypes.UnionWith(v2Types);

            var active = await db.GradingConfigurationRevisions.AsNoTracking()
                .Where(r => r.ClassOfferingId == classOfferingId &&
                    r.Status == GradingConfigurationStatus.Locked)
                .Select(r => r.ConfigurationJson)
                .SingleOrDefaultAsync(cancellationToken);

            bool previouslyWeightedAttendance = false;
            if (active is not null)
            {
                var activeDefinition =
                    JsonSerializer.Deserialize<GradingConfigurationDefinition>(active);
                GradingConfigurationRules.ValidateOrThrow(activeDefinition);
                previouslyWeightedAttendance = activeDefinition!.Components.Any(c =>
                    c.ComponentType == ComponentType.Attendance &&
                    c.IsEnabled && c.WeightPercent > 0m);
            }

            // Also protect existing materialized/legacy attendance grading.
            previouslyWeightedAttendance |= await db.GradingComponents
                .AsNoTracking().AnyAsync(c =>
                    c.ClassOfferingId == classOfferingId &&
                    c.ComponentType == ComponentType.Attendance &&
                    c.IsEnabled && c.WeightPercent > 0m, cancellationToken);

            bool attendanceRecorded = await db.AttendanceRecords.AsNoTracking()
                .AnyAsync(r => r.ClassOfferingId == classOfferingId, cancellationToken);

            // Policy-only attendance does not force attendance to have a weight.
            // If it was weighted, however, even a corrected/reset record is evidence.
            if (previouslyWeightedAttendance && attendanceRecorded)
                protectedTypes.Add(ComponentType.Attendance);

            var violations = new List<string>();
            foreach (var type in protectedTypes.OrderBy(t => t))
            {
                var proposed = proposal.Components.SingleOrDefault(c =>
                    c.ComponentType == type);

                if (proposed is null || !proposed.IsEnabled ||
                    proposed.WeightPercent <= 0m)
                {
                    violations.Add(
                        $"{type} has existing student assessment records and cannot be " +
                        "removed, disabled or assigned a zero weight.");
                }
            }

            // Activating a configuration that would use already-recorded
            // attendance also needs a grade-impact assessment, even if the
            // attendance previously served policy-monitoring purposes only.
            var proposedWeightedAttendance = proposal.Components.Any(c =>
                c.ComponentType == ComponentType.Attendance &&
                c.IsEnabled && c.WeightPercent > 0m);

            return new Assessment(
                violations,
                protectedTypes.Count != 0 ||
                (attendanceRecorded && proposedWeightedAttendance));
        }
    }
}
