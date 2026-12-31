using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace GradeProgressMonitoring.Models
{
    // An administrator records a registrar-confirmed individual deadline.
    // A student number never determines the admission date or applicable rule.
    public sealed class StudentResidencySnapshot
    {
        public int Id { get; set; }
        [Required, MaxLength(450)] public string StudentUserId { get; set; } = "";
        [Required, MaxLength(100)] public string StudentNumber { get; set; } = "";
        public int Revision { get; set; }
        [Required, MaxLength(150)] public string Program { get; set; } = "";
        [Range(1, 50)] public int MaximumYears { get; set; }
        public DateOnly FirstAdmissionDate { get; set; }
        public DateOnly LastEligibleDate { get; set; }
        public DateOnly VerifiedOn { get; set; }
        [Required, MaxLength(1000)] public string RegistrarReference { get; set; } = "";
        [MaxLength(500)] public string? ChangeReason { get; set; }
        public bool Withdrawn { get; set; }
        [Required, MaxLength(450)] public string RecordedByUserId { get; set; } = "";
        public DateTime RecordedAtUtc { get; set; }
    }

    public enum ResidencyAlert
    {
        Unverified = 0, WithinRecordedLimit = 1, Approaching = 2,
        NearDeadline = 3, DeadlineReached = 4, PastDeadline = 5
    }

    public enum AcademicRiskLevel
    {
        NoCurrentSignal = 0, NeedsData = 1, Monitor = 2, Priority = 3
    }

    public static class AcademicRiskRules
    {
        // These are proposed early-intervention windows, NOT institutional policy.
        public const int ResidencyWarningDays = 365;
        public const int ResidencyPriorityDays = 90;
        public static DateOnly PhilippineDate(DateTimeOffset now) =>
            DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(8)).DateTime);

        public static string NormalizeStudentNumber(string? number) =>
            (number ?? "").Trim().ToUpperInvariant();

        public static ResidencyAlert AssessResidency(StudentResidencySnapshot? record, DateOnly asOf)
        {
            if (record is null || record.Withdrawn || record.VerifiedOn > asOf)
                return ResidencyAlert.Unverified;
            int remaining = record.LastEligibleDate.DayNumber - asOf.DayNumber;
            return remaining < 0 ? ResidencyAlert.PastDeadline :
                remaining == 0 ? ResidencyAlert.DeadlineReached :
                remaining <= ResidencyPriorityDays ? ResidencyAlert.NearDeadline :
                remaining <= ResidencyWarningDays ? ResidencyAlert.Approaching :
                ResidencyAlert.WithinRecordedLimit;
        }

        public static AcademicRiskLevel AssessRisk(bool? isPassing, bool attendanceWarning,
            bool attendanceDropReview, int overdueUnencoded, ResidencyAlert residency,
            bool missingOrUnreviewedData)
        {
            if (isPassing == false || attendanceDropReview ||
                residency is ResidencyAlert.NearDeadline or ResidencyAlert.DeadlineReached or ResidencyAlert.PastDeadline)
                return AcademicRiskLevel.Priority;
            if (attendanceWarning || overdueUnencoded > 0 || residency == ResidencyAlert.Approaching)
                return AcademicRiskLevel.Monitor;
            return missingOrUnreviewedData ? AcademicRiskLevel.NeedsData : AcademicRiskLevel.NoCurrentSignal;
        }

        public static string ResidencyLabel(ResidencyAlert value) => value switch
        {
            ResidencyAlert.WithinRecordedLimit => "Within recorded limit",
            ResidencyAlert.Approaching => "Approaching deadline",
            ResidencyAlert.NearDeadline => "Deadline within 90 days",
            ResidencyAlert.DeadlineReached => "Last eligible date today",
            ResidencyAlert.PastDeadline => "Past recorded deadline",
            _ => "Needs registrar verification"
        };

        public static string RiskLabel(AcademicRiskLevel value) => value switch
        {
            AcademicRiskLevel.Priority => "Priority review",
            AcademicRiskLevel.Monitor => "Monitor / follow up",
            AcademicRiskLevel.NeedsData => "Needs data",
            _ => "No current signal"
        };

        public static void ValidateSnapshot(StudentResidencySnapshot row, DateOnly today)
        {
            if (string.IsNullOrWhiteSpace(row.StudentUserId) || row.StudentUserId.Length > 450 ||
                string.IsNullOrWhiteSpace(row.StudentNumber) || row.StudentNumber.Length > 100 ||
                row.StudentNumber != NormalizeStudentNumber(row.StudentNumber) ||
                row.Revision < 1 || string.IsNullOrWhiteSpace(row.Program) || row.Program.Length > 150 ||
                row.MaximumYears < 1 || row.MaximumYears > 50 ||
                row.FirstAdmissionDate == default || row.FirstAdmissionDate > row.VerifiedOn ||
                row.LastEligibleDate <= row.FirstAdmissionDate || row.VerifiedOn == default || row.VerifiedOn > today ||
                string.IsNullOrWhiteSpace(row.RegistrarReference) || row.RegistrarReference.Length > 1000 ||
                row.ChangeReason?.Length > 500 || string.IsNullOrWhiteSpace(row.RecordedByUserId) ||
                row.RecordedByUserId.Length > 450 || row.RecordedAtUtc.Kind != DateTimeKind.Utc ||
                row.RecordedAtUtc == default ||
                (row.Revision == 1 && (row.Withdrawn || row.ChangeReason is not null)) ||
                (row.Revision > 1 && string.IsNullOrWhiteSpace(row.ChangeReason)))
                throw new InvalidOperationException("Check the verified residency dates, student identity, official reference and revision reason.");
        }
    }
}
