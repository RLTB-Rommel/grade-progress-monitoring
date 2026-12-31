using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.EntityFrameworkCore;

namespace GradeProgressMonitoring.Services
{
    public class GradingTemplateService
    {
        private readonly ApplicationDbContext _db;

        public GradingTemplateService(ApplicationDbContext db)
        {
            _db = db;
        }

        // Retained for compatibility with the old Admin configuration page.
        public sealed record ComponentConfig(
            ComponentType ComponentType,
            bool IsEnabled,
            decimal WeightPercent);

        // The former direct-save route must not bypass approval.
        public Task ApplyTemplateAsync(
            int classOfferingId,
            IReadOnlyList<ComponentConfig> configs,
            bool openAllItemsForEncoding = true)
        {
            return Task.FromException(new InvalidOperationException(
                "Direct grading configuration is disabled. " +
                "Use the department head approval and activation workflow."));
        }

        // Called only by the future authorized revision activation workflow,
        // after it verifies approval, presentation, ownership and revision state.
        // The caller must use this same DbContext and transaction.
        // This method prepares changes but does NOT call SaveChanges.
        internal async Task PrepareTemplateAsync(
            int classOfferingId,
            GradingConfigurationDefinition configuration)
        {
            GradingConfigurationRules.ValidateOrThrow(configuration);

            if (_db.Database.CurrentTransaction is null)
                throw new InvalidOperationException(
                    "Grading template activation requires a database transaction.");

            var offering = await _db.ClassOfferings
                .Include(c => c.Components)
                    .ThenInclude(c => c.Items)
                .Include(c => c.Components)
                    .ThenInclude(c => c.LabRubricCriteria)
                .FirstOrDefaultAsync(c => c.ClassOfferingId == classOfferingId);

            if (offering is null)
                throw new InvalidOperationException("Class offering not found.");

            if (offering.ClassType != ClassType.Lecture &&
                offering.ClassType != ClassType.Laboratory)
                throw new InvalidOperationException("Invalid class type.");

            if (offering.Components.Any(c => !Enum.IsDefined(c.ComponentType)))
                throw new InvalidOperationException(
                    "An existing grading component has an invalid type.");

            if (offering.Components
                .GroupBy(c => c.ComponentType)
                .Any(g => g.Count() > 1))
            {
                throw new InvalidOperationException(
                    "Duplicate grading components require review.");
            }

            foreach (var rule in configuration.Components)
            {
                var component = offering.Components
                    .FirstOrDefault(c => c.ComponentType == rule.ComponentType);

                if (component is null)
                {
                    // Do not create new disabled components unnecessarily.
                    if (!rule.IsEnabled)
                        continue;

                    component = new GradingComponent
                    {
                        ClassOfferingId = offering.ClassOfferingId,
                        ComponentType = rule.ComponentType
                    };

                    offering.Components.Add(component);
                }

                component.IsEnabled = rule.IsEnabled;
                component.WeightPercent = rule.IsEnabled
                    ? rule.WeightPercent
                    : 0m;

                if (!rule.IsEnabled)
                {
                    // Preserve assessments and scores, but close encoding.
                    foreach (var item in component.Items)
                        item.IsOpenForEncoding = false;

                    continue;
                }

                EnsureItems(component, offering.ClassType, rule);
                // Version 1 keeps its legacy rubric definitions. Version 2 uses
                // the approved snapshot; never regenerate or overwrite old criteria.
                if (configuration.SchemaVersion == 1)
                    EnsureLabRubricCriteria(component, offering.ClassType);

                // Any newly activated revision requires a fresh opening check.
                // A previously confirmed maximum may be incompatible with the
                // proposed rubric, or a newly enabled penalty may need a deadline.
                foreach (var item in component.Items)
                    item.IsOpenForEncoding = false;
            }
        }

        private static ComponentItem? EnsureItem(
            GradingComponent component,
            string label,
            int orderNo,
            AssessmentPeriod period = AssessmentPeriod.None,
            QuizKind kind = QuizKind.None,
            bool createIfMissing = true)
        {
            // Match the old template label or an existing explicit
            // classification so a renamed exam/quiz is not duplicated.
            var matches = component.Items.Where(i =>
                string.Equals(i.Label, label, StringComparison.OrdinalIgnoreCase)
                || (period != AssessmentPeriod.None &&
                    i.Period == period && i.Kind == kind))
                .ToList();

            if (matches.Count > 1)
                throw new InvalidOperationException(
                    $"Duplicate assessment requires review: {label}.");

            var item = matches.SingleOrDefault();

            if (item is null)
            {
                if (!createIfMissing)
                    return null;

                item = new ComponentItem
                {
                    Label = label,
                    OrderNo = orderNo,
                    Period = period,
                    Kind = kind,
                    MaxScore = 100m,

                    IsMaxScoreConfirmed = false,
                    IsOpenForEncoding = false
                };

                component.Items.Add(item);
                return item;
            }

            // Classify legacy template items without resetting their scores,
            // maximum scores, confirmation records, labels or ordering.
            if (period != AssessmentPeriod.None)
            {
                if (item.Period != AssessmentPeriod.None &&
                    item.Period != period)
                    throw new InvalidOperationException(
                        $"Conflicting examination period: {item.Label}.");

                item.Period = period;
            }

            if (item.Kind != QuizKind.None && item.Kind != kind)
                throw new InvalidOperationException(
                    $"Conflicting quiz classification: {item.Label}.");

            if (kind != QuizKind.None)
                item.Kind = kind;

            return item;
        }

        private static void EnsureItems(
            GradingComponent component,
            ClassType classType,
            ComponentGradingRule rule)
        {
            switch (component.ComponentType)
            {
                case ComponentType.Attendance:
                case ComponentType.Activity:
                case ComponentType.Recitation:

                    for (int week = 1; week <= 18; week++)
                        EnsureItem(component, $"Week {week:00}", week);

                    break;

                case ComponentType.Quizzes:

                    var periods = new[]
                    {
                        (Period: AssessmentPeriod.Prelim, Name: "Prelim"),
                        (Period: AssessmentPeriod.Midterm, Name: "Midterm"),
                        (Period: AssessmentPeriod.Finals, Name: "Finals")
                    };

                    bool useConsideration = rule.CalculationMode ==
                        GradeCalculationMode.QuizReplacement;

                    int order = 1;

                    foreach (var period in periods)
                    {
                        EnsureItem(component,
                            $"{period.Name} - Short Quiz",
                            order++, period.Period, QuizKind.Short);

                        EnsureItem(component,
                            $"{period.Name} - Long Quiz",
                            order++, period.Period, QuizKind.Long);

                        var consideration = EnsureItem(component,
                            $"{period.Name} - Consideration Quiz",
                            order++, period.Period, QuizKind.Consideration,
                            createIfMissing: useConsideration);

                        // Preserve an existing consideration quiz
                        // even if replacement is disabled in a new revision.
                        if (!useConsideration && consideration is not null)
                            consideration.IsOpenForEncoding = false;
                    }

                    break;

                case ComponentType.MajorOrPractical:

                    if (classType == ClassType.Lecture)
                    {
                        EnsureItem(component, "Prelim Exam", 1,
                            AssessmentPeriod.Prelim);

                        EnsureItem(component, "Midterm Exam", 2,
                            AssessmentPeriod.Midterm);

                        EnsureItem(component, "Final Exam", 3,
                            AssessmentPeriod.Finals);
                    }
                    else
                    {
                        EnsureItem(component, "Practical Test 1", 1,
                            AssessmentPeriod.Prelim);

                        EnsureItem(component, "Practical Test 2", 2,
                            AssessmentPeriod.Midterm);

                        EnsureItem(component, "Practical Test 3", 3,
                            AssessmentPeriod.Finals);
                    }

                    break;

                case ComponentType.ReportingOrProject:

                    EnsureItem(component,
                        classType == ClassType.Lecture
                            ? "Reporting"
                            : "Final Project",
                        1);

                    break;
            }
        }

        private static void EnsureLabRubricCriteria(
            GradingComponent component,
            ClassType classType)
        {
            if (classType != ClassType.Laboratory)
                return;

            if (component.ComponentType != ComponentType.Activity)
                return;

            if (component.LabRubricCriteria.Any())
                return;

            component.LabRubricCriteria.Add(new LabRubricCriterion
            { Name = "Performance", WeightPercent = 10m });

            component.LabRubricCriteria.Add(new LabRubricCriterion
            { Name = "Results and Discussion", WeightPercent = 20m });

            component.LabRubricCriteria.Add(new LabRubricCriterion
            { Name = "Data Analysis", WeightPercent = 20m });

            component.LabRubricCriteria.Add(new LabRubricCriterion
            { Name = "Conclusion", WeightPercent = 20m });

            component.LabRubricCriteria.Add(new LabRubricCriterion
            { Name = "Laboratory Assessment", WeightPercent = 30m });
        }

        public static string GetComponentDisplayName(
            ComponentType componentType,
            ClassType classType)
        {
            return componentType switch
            {
                ComponentType.Attendance => "Attendance",

                ComponentType.Activity =>
                    classType == ClassType.Lecture
                        ? "In-Class Activities"
                        : "Laboratory Activity",

                ComponentType.Recitation => "Recitation",

                ComponentType.Quizzes => "Quizzes",

                ComponentType.MajorOrPractical =>
                    classType == ClassType.Lecture
                        ? "Major Exams"
                        : "Practical Tests",

                ComponentType.ReportingOrProject =>
                    classType == ClassType.Lecture
                        ? "Reporting"
                        : "Final Project",

                _ => componentType.ToString()
            };
        }
    }
}
