using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace GradeProgressMonitoring.Models
{
    public enum ParticipationMethod
    {
        OralResponse = 1,
        WrittenResponse = 2,
        QuestionAsked = 3,
        BoardWork = 4,
        GroupContribution = 5,
        LearningJournal = 6,
        Other = 7
    }

    public enum ParticipationOutcome
    {
        Offered = 1,
        Completed = 2,
        MakeUpPending = 3,
        Declined = 4,
        Voided = 5
    }

    // One append-only snapshot per opportunity revision. The original offer
    // and all corrections are retained. Nothing here is an assessment score.
    public sealed class ParticipationOpportunityEvent
    {
        public int Id { get; set; }
        [Required, MaxLength(32)]
        public string OpportunityKey { get; set; } = "";
        public int Revision { get; set; }
        public int ClassOfferingId { get; set; }
        public int EnrollmentId { get; set; }
        public int AttendanceMeetingId { get; set; }
        public ParticipationMethod Method { get; set; }
        public ParticipationOutcome Outcome { get; set; }
        [Required, MaxLength(150)]
        public string Topic { get; set; } = "";
        [MaxLength(500)]
        public string? StudentFeedback { get; set; }
        [MaxLength(500)]
        public string? ChangeReason { get; set; }
        [Required, MaxLength(450)]
        public string RecordedByUserId { get; set; } = "";
        public DateTime RecordedAtUtc { get; set; }
    }

    public static class ParticipationMonitoringRules
    {
        public sealed record Summary(int Offered, int Completed, int Pending, int Declined);

        // Call only on records already scoped to the authorized class/student.
        public static List<ParticipationOpportunityEvent> Latest(
            IEnumerable<ParticipationOpportunityEvent> events) =>
            events.GroupBy(e => e.OpportunityKey)
                .Select(g => g.OrderByDescending(e => e.Revision).ThenByDescending(e => e.Id).First())
                .ToList();

        public static Summary Compute(IEnumerable<ParticipationOpportunityEvent> events)
        {
            var active = Latest(events).Where(e => e.Outcome != ParticipationOutcome.Voided).ToList();
            return new Summary(active.Count,
                active.Count(e => e.Outcome == ParticipationOutcome.Completed),
                active.Count(e => e.Outcome is ParticipationOutcome.Offered or ParticipationOutcome.MakeUpPending),
                active.Count(e => e.Outcome == ParticipationOutcome.Declined));
        }

        public static string MethodLabel(ParticipationMethod method) => method switch
        {
            ParticipationMethod.OralResponse => "Oral response",
            ParticipationMethod.WrittenResponse => "Written response / exit ticket",
            ParticipationMethod.QuestionAsked => "Relevant question",
            ParticipationMethod.BoardWork => "Board work / problem-solving",
            ParticipationMethod.GroupContribution => "Individual group contribution",
            ParticipationMethod.LearningJournal => "Notebook / learning journal",
            ParticipationMethod.Other => "Other equivalent activity",
            _ => "Needs review"
        };

        public static string OutcomeLabel(ParticipationOutcome outcome) => outcome switch
        {
            ParticipationOutcome.Offered => "Offered / pending",
            ParticipationOutcome.Completed => "Completed",
            ParticipationOutcome.MakeUpPending => "Make-up pending",
            ParticipationOutcome.Declined => "Declined",
            ParticipationOutcome.Voided => "Voided (correction)",
            _ => "Needs review"
        };

        public static void ValidateSnapshot(ParticipationOpportunityEvent row)
        {
            if (!Guid.TryParseExact(row.OpportunityKey, "N", out _) ||
                row.Revision <= 0 || row.ClassOfferingId <= 0 || row.EnrollmentId <= 0 ||
                row.AttendanceMeetingId <= 0 || !Enum.IsDefined(row.Method) ||
                !Enum.IsDefined(row.Outcome) || string.IsNullOrWhiteSpace(row.Topic) ||
                row.Topic.Length > 150 || row.StudentFeedback?.Length > 500 ||
                row.ChangeReason?.Length > 500 || string.IsNullOrWhiteSpace(row.RecordedByUserId) ||
                row.RecordedByUserId.Length > 450 || row.RecordedAtUtc.Kind != DateTimeKind.Utc ||
                row.RecordedAtUtc == default ||
                (row.Revision == 1 && (row.ChangeReason is not null || row.Outcome == ParticipationOutcome.Voided)) ||
                (row.Revision > 1 && string.IsNullOrWhiteSpace(row.ChangeReason)))
                throw new InvalidOperationException("The participation record is invalid. Check the activity, status and correction reason.");
        }
    }
}
