using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace GradeProgressMonitoring.Services;

public sealed record QualityCurriculum(int Id, string Program, string ProgramCode, string Curriculum, string EffectiveYear, string Department, int DepartmentId, string College);
public sealed record QualityDepartmentProgram(int DepartmentId,string Department,string College,int? ProgramId,string Code,string Name,bool Active,int ActiveCurricula);
public sealed record QualityCatalogCourse(int Id, string Code, string Title, string Units, string Year, string Term);
public sealed record QualityAssignment(string Name, string Position, string Code, string Subject, string Term, string Year);
public sealed record QualityAssessment(int ClassId, int ItemId, string Code, string Subject, string Section, string Term, string Year, string Label);
public sealed record QualityResult(string Label, int Enrolled, int Scored, int Attained, int Invalid, decimal ScoreThreshold, decimal Target, string CapturedUtc)
{
    public decimal? Rate => Scored == 0 ? null : Math.Round(100m * Attained / Scored, 2);
    public bool Complete => Enrolled > 0 && Scored == Enrolled && Invalid == 0;
    public bool MeetsTarget => Complete && 100m * Attained / Scored >= Target;
    public string Interpretation => !Complete ? "Incomplete evidence; review roster and scores" : MeetsTarget ? "Target attained" : "Target not attained";
}
public sealed record QualityHistory(int Revision, string SavedUtc, string Actor, string Note);
public sealed record QualityState(int Revision, QualityPackage Draft, QualityPackage? Baseline, int BaselineRevision, List<QualityHistory> History);

public sealed class QualityPackage
{
    public string Source { get; set; } = "";
    public string Description { get; set; } = "";
    public string FieldOfStudy { get; set; } = "";
    public string Careers { get; set; } = "";
    public string AlliedPrograms { get; set; } = "";
    public string Objectives { get; set; } = "";
    public string InstitutionalOutcomes { get; set; } = "";
    public string AssessmentFramework { get; set; } = "";
    public string CqiFramework { get; set; } = "";
    public string Obtl { get; set; } = "";
    public string CompetencyStandards { get; set; } = "";
    public string SupportingDocuments { get; set; } = "";
    public string FacultyNotes { get; set; } = "";
    public string LibraryNotes { get; set; } = "";
    public string LaboratoryNotes { get; set; } = "";
    public string ReviewReference { get; set; } = "";
    public string SnapshotProgram { get; set; } = "";
    public string SnapshotCurriculum { get; set; } = "";
    public string SnapshotYear { get; set; } = "";
    public string SnapshotDepartment { get; set; } = "";
    public List<string> ReviewedGaps { get; set; } = new();
    public List<QualityOutcome> Outcomes { get; set; } = new();
    public List<QualityIndicator> Indicators { get; set; } = new();
    public List<QualityCourse> Courses { get; set; } = new();
    // Source specifications are references, not additional curriculum course rows.
    public List<QualityCourse> ReferenceSpecifications { get; set; } = new();
    public List<QualityResource> Resources { get; set; } = new();
    public List<QualityCqi> Cqi { get; set; } = new();
    public List<QualityAssignment> AssignmentSnapshot { get; set; } = new();
    public string AssignmentCapturedUtc { get; set; } = "";
    public string AssignmentSchoolYears { get; set; } = "";
}
public sealed class QualityOutcome
{
    public string Code { get; set; } = "";
    public string Text { get; set; } = "";
}
public sealed class QualityIndicator
{
    public string Code { get; set; } = "";
    public string Criterion { get; set; } = "";
    public string Courses { get; set; } = "";
    public string Methods { get; set; } = "";
    public string Standard { get; set; } = "";
}
public sealed class QualityCourse
{
    public string Key { get; set; } = Guid.NewGuid().ToString("N");
    public int CatalogId { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string Units { get; set; } = "";
    public string Year { get; set; } = "";
    public string Term { get; set; } = "";
    public string Category { get; set; } = "";
    public string LectureLabHours { get; set; } = "";
    public string Prerequisites { get; set; } = "";
    public string Description { get; set; } = "";
    public string CourseOutcomes { get; set; } = "";
    public string Outline { get; set; } = "";
    public string SourceOutcomeLinks { get; set; } = "";
    public string SpecificationReference { get; set; } = "";
    public Dictionary<string,string> Mapping { get; set; } = new();
    public string Activities { get; set; } = "";
    public string Assessment { get; set; } = "";
    public string Grading { get; set; } = "";
    public string References { get; set; } = "";
    public string Policies { get; set; } = "";
    public string RevisionNote { get; set; } = "";
    public string FacultyCompetencies { get; set; } = "";
}
public sealed class QualityResource
{
    public string Kind { get; set; } = "Laboratory";
    public string CourseKey { get; set; } = "";
    public string Name { get; set; } = "";
    public string Reference { get; set; } = "";
    public int? Required { get; set; }
    public int? Available { get; set; }
    public string Verification { get; set; } = "";
    public int? Gap => Required.HasValue && Available.HasValue ? Math.Max(0, Required.Value - Available.Value) : null;
}
public sealed class QualityCqi
{
    public string Key { get; set; } = Guid.NewGuid().ToString("N");
    public string CourseKey { get; set; } = "";
    public string Outcome { get; set; } = "";
    public decimal ScoreThreshold { get; set; } = 75;
    public decimal Target { get; set; } = 80;
    public QualityResult? Before { get; set; }
    public QualityResult? After { get; set; }
    public string Cause { get; set; } = "";
    public string Action { get; set; } = "";
    public string Owner { get; set; } = "";
    public string Due { get; set; } = "";
    public string FollowUp { get; set; } = "";
}
public static class QualityRules
{
    public static bool Blank(string? s) => string.IsNullOrWhiteSpace(s) || s.Contains("[NEEDS INPUT",StringComparison.OrdinalIgnoreCase);
    public static string Missing(string? s) => string.IsNullOrWhiteSpace(s) ? "[NEEDS INPUT]" : s!;
    public static string CourseName(QualityPackage p, string key) => p.Courses.FirstOrDefault(x => x.Key == key) is QualityCourse c ? (c.Code + " " + c.Title).Trim() : "Not linked";
    public static bool HasGaps(QualityCourse c) => new[] { c.Code,c.Title,c.Units,c.Year,c.Term,c.Category,c.LectureLabHours,c.Prerequisites,c.Description,c.CourseOutcomes,c.Outline,c.Activities,c.Assessment,c.Grading,c.References,c.Policies,c.RevisionNote }.Any(Blank) || !c.Mapping.Values.Any(v => v is "I" or "E" or "D");
    public static List<string> Readiness(QualityPackage p, List<QualityCatalogCourse> catalog)
    {
        var gaps = new List<string>();
        if (new[] { p.Description,p.FieldOfStudy,p.Careers,p.AlliedPrograms,p.Objectives,p.InstitutionalOutcomes,p.AssessmentFramework,p.CqiFramework,p.Obtl,p.CompetencyStandards }.Any(Blank)) gaps.Add("Complete program profile, objectives and approved framework references.");
        if (p.Outcomes.Count == 0 || p.Outcomes.Any(x=>Blank(x.Text))) gaps.Add("Complete program outcomes.");
        if (p.Indicators.Count == 0 || p.Indicators.Any(x=>new[]{x.Code,x.Criterion,x.Courses,x.Methods,x.Standard}.Any(Blank))) gaps.Add("Complete indicators, key courses, assessment methods and standards.");
        if (p.Courses.Count == 0) gaps.Add("No curriculum courses recorded.");
        var incomplete = p.Courses.Count(HasGaps);
        if (incomplete > 0) gaps.Add($"{incomplete} course(s) have incomplete specifications, syllabus fields or mapping.");
        var unlinked = p.Courses.Count(x=>x.CatalogId == 0 || !catalog.Any(y=>y.Id==x.CatalogId));
        if (unlinked > 0) gaps.Add($"{unlinked} course(s) are not linked to the current active subject catalog.");
        var absent = catalog.Count(x=>!p.Courses.Any(y=>y.CatalogId==x.Id));
        if (absent>0) gaps.Add($"{absent} active catalog course(s) are not included in the draft.");
        var drift=p.Courses.Count(c=>catalog.Any(a=>a.Id==c.CatalogId && (a.Code!=c.Code || a.Title!=c.Title || a.Units!=c.Units || a.Year!=c.Year || a.Term!=c.Term)));
        if(drift>0) gaps.Add($"{drift} linked course(s) differ from current catalog metadata. Review the catalog link and revalidate the syllabus.");
        if (p.Outcomes.Any(o=>!p.Courses.Any(c=>c.Mapping.ContainsKey(o.Code)))) gaps.Add("One or more program outcomes have no curriculum mapping.");
        if (p.Courses.Any(c=>Blank(c.FacultyCompetencies))) gaps.Add("Record faculty competency requirements for each course.");
        if (Blank(p.FacultyNotes) || Blank(p.AssignmentCapturedUtc) || p.AssignmentSnapshot.Count==0) gaps.Add("Complete official faculty evidence and capture available class assignments.");
        if (Blank(p.LibraryNotes) || Blank(p.LaboratoryNotes)) gaps.Add("Review library and laboratory evidence.");
        if (p.Resources.All(r=>r.Kind!="Library") || p.Resources.All(r=>r.Kind!="Laboratory") || p.Resources.Any(r=>Blank(r.Verification) || Blank(r.Name) || (r.Kind=="Laboratory" && r.Gap is null))) gaps.Add("Record and verify resource requirements and availability.");
        if (p.Resources.Any(r=>r.Gap>0)) gaps.Add("Resource shortages require review.");
        if (p.Cqi.Count==0 || p.Cqi.Any(q=>Blank(q.Outcome) || q.Before?.Complete != true || (!q.Before.MeetsTarget && (Blank(q.Cause)||Blank(q.Action)||Blank(q.Owner)||Blank(q.Due)||q.After?.Complete!=true||Blank(q.FollowUp))))) gaps.Add("Complete outcome evidence and follow-up on unmet targets.");
        if (Blank(p.SupportingDocuments)) gaps.Add("Record remaining annexes and approved supporting-document references.");
        if (Blank(p.ReviewReference)) gaps.Add("Record the academic review reference before taking a reviewed snapshot.");
        return gaps;
    }
    public static List<string> Impact(QualityPackage current, QualityPackage? old)
    {
        var changes = new List<string>();
        if(old is null) return changes;
        foreach(var c in current.Courses)
        {
            var b=old.Courses.FirstOrDefault(x=>x.Key==c.Key);
            if(b is null) changes.Add($"Added {c.Code} {c.Title}: review syllabus, outcomes, qualifications, resources and teaching assignment.");
            else if(JsonSerializer.Serialize(c)!=JsonSerializer.Serialize(b))
            {
                var affected=new List<string>();
                if(c.CatalogId!=b.CatalogId||c.Code!=b.Code||c.Title!=b.Title||c.Units!=b.Units||c.Year!=b.Year||c.Term!=b.Term||c.Prerequisites!=b.Prerequisites||c.LectureLabHours!=b.LectureLabHours||c.Category!=b.Category)
                    affected.Add("program of study, workload and prerequisites");
                if(c.CourseOutcomes!=b.CourseOutcomes||JsonSerializer.Serialize(c.Mapping)!=JsonSerializer.Serialize(b.Mapping))
                    affected.Add("outcome coverage and assessment alignment");
                if(c.Description!=b.Description||c.Outline!=b.Outline||c.Activities!=b.Activities||c.Assessment!=b.Assessment||c.Grading!=b.Grading||c.Policies!=b.Policies||c.RevisionNote!=b.RevisionNote)
                    affected.Add("course specifications and syllabi");
                if(c.FacultyCompetencies!=b.FacultyCompetencies)affected.Add("faculty competency and training needs");
                if(c.References!=b.References||c.LectureLabHours!=b.LectureLabHours)affected.Add("learning resources and facilities");
                if(affected.Count==0)affected.Add("reference evidence");
                changes.Add($"Changed {c.Code} {c.Title}: review {string.Join("; ",affected)}.");
            }
        }
        foreach(var b in old.Courses.Where(x=>!current.Courses.Any(c=>c.Key==x.Key)))
            changes.Add($"Removed {b.Code} {b.Title}: review prerequisite chains, outcomes coverage, resources and affected teaching assignments.");
        if(JsonSerializer.Serialize(current.Outcomes)!=JsonSerializer.Serialize(old.Outcomes) || JsonSerializer.Serialize(current.Indicators)!=JsonSerializer.Serialize(old.Indicators))
            changes.Add("Program outcomes or indicators changed: revalidate every affected course mapping and assessment standard.");
        if(JsonSerializer.Serialize(current.Resources)!=JsonSerializer.Serialize(old.Resources)) changes.Add("Resource requirements or availability changed: review gaps and procurement priorities.");
        return changes;
    }
}
