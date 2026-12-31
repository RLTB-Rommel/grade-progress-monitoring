using System;
using System.ComponentModel.DataAnnotations;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GradeProgressMonitoring.Models;

public enum VerifiedAcademicStatus
{
    Unknown = 0, NoWarningOrProbation = 1, Warning = 2, Probation = 3, PermanentlyDismissed = 4
}
public enum VerifiedHistoryAnswer { Unknown = 0, No = 1, Yes = 2 }
public enum RetentionReviewLevel
{
    NeedsData = 0, NoFailedUnits = 1, WarningReview = 2, ProbationReview = 3,
    PolicyClarification = 4, DismissalReview = 5
}

// One verified official term summary, never a running grade. Units are hundredths
// to preserve fractional credits and integer comparison in SQLite.
public sealed class StudentAcademicTermSnapshot
{
    public int Id { get; set; }
    [Required, MaxLength(450)] public string StudentUserId { get; set; } = "";
    [Required, MaxLength(100)] public string StudentNumber { get; set; } = "";
    public int SchoolYearStart { get; set; }
    [Required, MaxLength(30)] public string Term { get; set; } = "";
    public int Revision { get; set; }
    public int EnrolledUnits100 { get; set; }
    public int? FailedUnits100 { get; set; }
    public int? FailedSubjects { get; set; }
    public int? OfficiallyDroppedSubjects { get; set; }
    public VerifiedAcademicStatus StatusDuringTerm { get; set; }
    public VerifiedAcademicStatus ConfirmedOutcome { get; set; }
    public VerifiedHistoryAnswer PriorWarning { get; set; }
    public VerifiedHistoryAnswer PriorProbation { get; set; }
    public DateOnly VerifiedOn { get; set; }
    [Required, MaxLength(1000)] public string RegistrarReference { get; set; } = "";
    [MaxLength(500)] public string? ChangeReason { get; set; }
    public bool Withdrawn { get; set; }
    [Required, MaxLength(450)] public string RecordedByUserId { get; set; } = "";
    public DateTime RecordedAtUtc { get; set; }
}

public sealed record RetentionPolicy(decimal WarningMax, decimal ProbationMax,
    decimal DismissalMin, string Reference)
{
    public static RetentionPolicy Default { get; } =
        new(3m, 6m, 9m, "TUP Code of 2022, Articles 274–279 (review required)");
    public bool IsValid => WarningMax > 0m && WarningMax < ProbationMax &&
        ProbationMax < DismissalMin && DismissalMin <= 100m &&
        decimal.Round(WarningMax, 2) == WarningMax &&
        decimal.Round(ProbationMax, 2) == ProbationMax &&
        decimal.Round(DismissalMin, 2) == DismissalMin &&
        !string.IsNullOrWhiteSpace(Reference);
}

public sealed record RetentionAssessment(RetentionReviewLevel Level, string Reason);
public static class AcademicRetentionRules
{
    public static readonly IReadOnlyList<string> Terms = Array.AsReadOnly(new[]
    {
        "1st Semester", "2nd Semester", "3rd Semester", "4th Semester",
        "1st Trimester", "2nd Trimester", "3rd Trimester", "Summer"
    });

    public static int? ParseSchoolYear(string? year)
    {
        if (year is null) return null;
        var p = year.Trim().Split('-');
        return p.Length == 2 && int.TryParse(p[0], out var a) &&
            int.TryParse(p[1], out var b) && a is >= 1900 and <= 2100 && b == a + 1 ? a : null;
    }

    public static string YearLabel(int year) => $"{year}-{year + 1}";
    public static int TermOrder(string term) => term switch
    {
        "1st Semester" or "1st Trimester" => 1,
        "2nd Semester" or "2nd Trimester" => 2,
        "3rd Semester" or "3rd Trimester" => 3,
        "4th Semester" => 4,
        "Summer" => 5,
        _ => 0
    };
    public static bool AtOrBefore(int year, string term, int classYear, string classTerm) =>
        year < classYear || (year == classYear && (term == classTerm ||
            (term.EndsWith("Semester", StringComparison.Ordinal) && classTerm.EndsWith("Semester", StringComparison.Ordinal) ||
             term.EndsWith("Trimester", StringComparison.Ordinal) && classTerm.EndsWith("Trimester", StringComparison.Ordinal) ||
             classTerm == "Summer") && TermOrder(term) < TermOrder(classTerm)));

    public static string StatusLabel(VerifiedAcademicStatus s) => s switch
    {
        VerifiedAcademicStatus.NoWarningOrProbation => "No warning / probation recorded",
        VerifiedAcademicStatus.Warning => "Warning",
        VerifiedAcademicStatus.Probation => "Probation",
        VerifiedAcademicStatus.PermanentlyDismissed => "Permanent dismissal",
        _ => "Not confirmed"
    };
    public static string ReviewLabel(RetentionReviewLevel s) => s switch
    {
        RetentionReviewLevel.NoFailedUnits => "No failed units recorded",
        RetentionReviewLevel.WarningReview => "Warning review",
        RetentionReviewLevel.ProbationReview => "Probation review",
        RetentionReviewLevel.DismissalReview => "Dismissal review",
        RetentionReviewLevel.PolicyClarification => "Policy / history review",
        _ => "Final grades not verified"
    };
    public static string Units(int? units100) => units100.HasValue
        ? (units100.Value / 100m).ToString("0.##", CultureInfo.CurrentCulture) : "—";
    public static int ToUnits100(decimal units)
    {
        if (units < 0m || units > 100m || decimal.Round(units, 2) != units)
            throw new InvalidOperationException("Enter units from 0 to 100 with no more than two decimal places.");
        return (int)(units * 100m);
    }

    // These are advisory interpretations, not an official academic decision.
    // The overlapping 3/6 thresholds are interpreted in ascending bands; the
    // unaddressed interval between probation and dismissal is never guessed.
    public static RetentionAssessment Assess(StudentAcademicTermSnapshot? row, RetentionPolicy policy)
    {
        if (!policy.IsValid)
            return new(RetentionReviewLevel.PolicyClarification, "Retention policy configuration requires review.");
        if (row is null || row.Withdrawn || !row.FailedUnits100.HasValue)
            return new(RetentionReviewLevel.NeedsData, "A complete registrar-confirmed final term summary is required.");
        decimal failed = row.FailedUnits100.Value / 100m;
        if (row.StatusDuringTerm == VerifiedAcademicStatus.Probation && row.FailedSubjects > 0)
            return new(RetentionReviewLevel.DismissalReview, "Any failure during verified probation requires dismissal review (Art. 278b).");
        if (failed == 0)
            return row.FailedSubjects > 0
                ? new(RetentionReviewLevel.PolicyClarification, "A failed zero-credit subject is recorded; confirm its treatment.")
                : new(RetentionReviewLevel.NoFailedUnits, "No failed units in the verified summary; official standing is separate.");
        if (failed >= policy.DismissalMin)
            return new(RetentionReviewLevel.DismissalReview, "Failed units meet the dismissal-review threshold.");
        if (failed > policy.ProbationMax)
            return new(RetentionReviewLevel.PolicyClarification, "Failed units are between the probation and dismissal thresholds; confirm the applicable rule.");
        if (row.StatusDuringTerm == VerifiedAcademicStatus.Unknown)
            return new(RetentionReviewLevel.PolicyClarification, "Verify whether the student was under probation in this term.");
        bool repeatWarning = (row.PriorWarning == VerifiedHistoryAnswer.Yes || row.StatusDuringTerm == VerifiedAcademicStatus.Warning) && failed >= policy.WarningMax;
        if (failed > policy.WarningMax || repeatWarning)
        {
            if (row.PriorProbation != VerifiedHistoryAnswer.No)
                return new(RetentionReviewLevel.PolicyClarification,
                    "Potential probation threshold; prior probation history must be resolved under Article 278b.");
            return new(RetentionReviewLevel.ProbationReview, repeatWarning
                ? "Repeated warning-level failure (Art. 278a)." : "Failed units meet the probation-review band.");
        }
        if (row.StatusDuringTerm == VerifiedAcademicStatus.Unknown ||
            (failed == policy.WarningMax && row.PriorWarning == VerifiedHistoryAnswer.Unknown))
            return new(RetentionReviewLevel.PolicyClarification, "Verify warning and probation history before applying the rule.");
        return new(RetentionReviewLevel.WarningReview, "Failed units meet the warning-review band.");
    }

    public static void Validate(StudentAcademicTermSnapshot r, DateOnly today)
    {
        if (string.IsNullOrWhiteSpace(r.StudentUserId) || r.StudentUserId.Length > 450 ||
            string.IsNullOrWhiteSpace(r.StudentNumber) || r.StudentNumber.Length > 100 ||
            r.StudentNumber != AcademicRiskRules.NormalizeStudentNumber(r.StudentNumber) ||
            r.SchoolYearStart is < 1900 or > 2100 || !Terms.Contains(r.Term) || r.Revision < 1 ||
            r.EnrolledUnits100 is < 1 or > 10000 ||
            r.FailedUnits100.HasValue != r.FailedSubjects.HasValue ||
            (r.FailedUnits100 is int fu && (fu < 0 || fu > r.EnrolledUnits100)) ||
            r.FailedSubjects is < 0 or > 100 || r.OfficiallyDroppedSubjects is < 0 or > 100 ||
            (r.FailedUnits100 > 0 && r.FailedSubjects == 0) ||
            !Enum.IsDefined(r.StatusDuringTerm) || !Enum.IsDefined(r.ConfirmedOutcome) ||
            !Enum.IsDefined(r.PriorWarning) || !Enum.IsDefined(r.PriorProbation) ||
            r.VerifiedOn == default || r.VerifiedOn > today ||
            string.IsNullOrWhiteSpace(r.RegistrarReference) || r.RegistrarReference.Length > 1000 ||
            string.IsNullOrWhiteSpace(r.RecordedByUserId) || r.RecordedByUserId.Length > 450 ||
            r.RecordedAtUtc.Kind != DateTimeKind.Utc || r.RecordedAtUtc == default ||
            r.ChangeReason?.Length > 500 ||
            (r.Revision == 1 && (r.Withdrawn || r.ChangeReason is not null)) ||
            (r.Revision > 1 && string.IsNullOrWhiteSpace(r.ChangeReason)))
            throw new InvalidOperationException("Check the verified student, term, units, final counts, status, date, reference and revision reason.");
    }
}
