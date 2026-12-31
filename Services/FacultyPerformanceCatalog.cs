using System.Collections.Generic;
using System.Linq;

namespace GradeProgressMonitoring.Services
{
    // Reference indicators transcribed from the supplied 2025 TUP IPCR form.
    // No claim is made that these remain the approved indicators for a new year.
    public static class FacultyPerformanceCatalog
    {
        public const string Version = "TUP-IPCR-reference-2025-v1";
        public sealed record Indicator(string Id, string Dimension, string Measure);
        public sealed record Group(string Id, string Function, string Label, string Reference, IReadOnlyList<Indicator> Indicators);
        public static IReadOnlyList<Group> Groups { get; } = new Group[]
        {
            new("A", "Core functions", "Higher and Advanced Education — examinations and syllabus coverage", "PBB1-Outcome1 / SUC-KRA1-9; choose at least one in E, Q and T when applicable.", new Indicator[]
            {
                new("A-E1", "E", "Conducted/facilitated at least 1 pre-board/departmental exam."),
                new("A-E2", "E", "Conducted/facilitated at least 2 pre-board/departmental exam review classes."),
                new("A-Q1", "Q", "Achieved at least 60% average rating of pre-board/departmental exam results."),
                new("A-Q2", "Q", "Implemented at least 90% of the requirements of the syllabus per subject taught."),
                new("A-T1", "T", "Conducted/facilitated the pre-board/department exams/review classes as scheduled."),
                new("A-T2", "T", "Completed/facilitated the syllabus as scheduled.")
            }),
            new("B", "Core functions", "Higher and Advanced Education — teaching, intervention and reporting", "PBB1-Output1 / SUC-KRA1-1 / PBB2-Output1.", new Indicator[]
            {
                new("B-E1", "E", "Conducted intervention activities (coaching, tutorial, special class, etc.) at least 1 session per week."),
                new("B-E2", "E", "Enhance the syllabi of assigned subjects by at least once per year."),
                new("B-Q1", "Q", "Achieved at least 80% QCE rating on teaching effectiveness."),
                new("B-T1", "T", "Uploaded/submitted the grading sheets on time."),
                new("B-T2", "T", "Submitted all reportorial documents on time (syllabus etc.)."),
                new("B-T3", "T", "Attended at least 80% of the mandatory/university-wide activities.")
            }),
            new("C", "Support functions", "Faculty development", "PBB5-1 / SUC-KRA4-3 b.", new Indicator[]
            {
                new("C-E1", "E", "Attended at least 1 relevant international advanced studies/training/conferences based on approved faculty/admin staff development plan."),
                new("C-E2", "E", "Attended at least 1 local/national advanced studies/training/conferences based on approved faculty/admin staff development plan."),
                new("C-E3", "E", "Complied at least 5 CPD units per year as required by PRC and based on approved faculty/admin staff development plan."),
                new("C-Q1", "Q", "Earned at least 80% training effectiveness evaluation (TNE) rating in coordination with HRMS."),
                new("C-T1", "T", "Conducted an echo seminar/training/TNA/TNE within 1 month after the activity.")
            }),
            new("D", "Support functions", "Support to operations — quality management", "PBB5-2.", new Indicator[]
            {
                new("D-E1", "E", "Earned at least 20.5 points (OFI) in 5S audit rating in area assigned."),
                new("D-E2", "E", "Resolved at least 50% of all Corrective Action Reports (CAR) assigned."),
                new("D-Q1", "Q", "Earned 75% average effectiveness of assigned CAR."),
                new("D-T1", "T", "Submitted assigned CAR within 2 days upon issuance."),
                new("D-T2", "T", "Resolved assigned controllable CAR findings within 20 days."),
                new("D-T3", "T", "Resolved assigned infrastructure-related CARs within 6 months.")
            })
        };
        public static string PeriodLabel(int year, int half) =>
            half == 1 ? $"JANUARY TO JUNE {year}" : $"JULY TO DECEMBER {year}";
    }
}
