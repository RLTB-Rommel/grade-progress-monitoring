using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GradeProgressMonitoring.Services;

public static class StrideQualityRegistration
{
    public static async Task InitializeStrideQualityAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "StrideQualityRevisions" (
              "CurriculumId" INTEGER NOT NULL,
              "Revision" INTEGER NOT NULL CHECK ("Revision">0),
              "PackageJson" TEXT NOT NULL,
              "Reviewed" INTEGER NOT NULL CHECK ("Reviewed" IN (0,1)),
              "SavedUtc" TEXT NOT NULL,
              "ActorUserId" TEXT NOT NULL,
              "Note" TEXT NOT NULL,
              PRIMARY KEY ("CurriculumId","Revision"),
              FOREIGN KEY ("CurriculumId") REFERENCES "CurriculumVersions"("Id") ON DELETE RESTRICT
            );
            """);
    }
}

public sealed class StrideQualityService(IServiceScopeFactory scopes)
{
    private const string CurriculumSql = """
        SELECT c."Id",p."Name",p."Code",c."Name",c."EffectiveSchoolYear",d."Name",d."Id",col."Name"
        FROM "CurriculumVersions" c JOIN "AcademicPrograms" p ON p."Id"=c."AcademicProgramId"
        JOIN "Departments" d ON d."Id"=p."DepartmentId"
        JOIN "Colleges" col ON col."Id"=d."CollegeId"
        WHERE c."IsActive"=TRUE AND p."IsActive"=TRUE AND d."IsActive"=TRUE AND col."IsActive"=TRUE
          AND (@admin=1 OR EXISTS (SELECT 1 FROM "DepartmentHeadAssignments" h
                WHERE h."DepartmentId"=d."Id" AND h."UserId"=@user AND h."EndedAtUtc" IS NULL))
        """;
    private static string Now() => DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
    private static string S(DbDataReader r,int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i),CultureInfo.InvariantCulture) ?? "";
    private static int I(DbDataReader r,int i) => Convert.ToInt32(r.GetValue(i),CultureInfo.InvariantCulture);
    private static async Task<T> Command<T>(ApplicationDbContext db,string sql,Func<DbCommand,Task<T>> run,params (string Name,object Value)[] args)
    {
        var connection=db.Database.GetDbConnection();
        bool opened=connection.State!=ConnectionState.Open;
        if(opened) await db.Database.OpenConnectionAsync();
        try
        {
            await using var cmd=connection.CreateCommand();
            cmd.CommandText=sql;
            cmd.CommandTimeout=30;
            foreach(var (name,value) in args)
            {
                var p=cmd.CreateParameter(); p.ParameterName=name; p.Value=value; cmd.Parameters.Add(p);
            }
            return await run(cmd);
        }
        finally { if(opened) await db.Database.CloseConnectionAsync(); }
    }
    private static Task<List<T>> Query<T>(ApplicationDbContext db,string sql,Func<DbDataReader,T> project,params (string,object)[] args)
        => Command(db,sql,async cmd=>{
            var list=new List<T>(); await using var reader=await cmd.ExecuteReaderAsync();
            while(await reader.ReadAsync()) list.Add(project(reader)); return list;
        },args);
    private static async Task<(string User,bool Admin)> Actor(ClaimsPrincipal actor,UserManager<ApplicationUser> users)
    {
        var id=actor.FindFirstValue(ClaimTypes.NameIdentifier);
        if(actor.Identity?.IsAuthenticated!=true || string.IsNullOrWhiteSpace(id)) throw new UnauthorizedAccessException();
        var user=await users.FindByIdAsync(id);
        if(user is null || (users.SupportsUserLockout && await users.IsLockedOutAsync(user))) throw new UnauthorizedAccessException();
        var admin=actor.IsInRole("Admin") && await users.IsInRoleAsync(user,"Admin");
        if(!admin && !(actor.IsInRole("DepartmentHead") && await users.IsInRoleAsync(user,"DepartmentHead"))) throw new UnauthorizedAccessException();
        return (id,admin);
    }
    private static Task<List<QualityCurriculum>> Curricula(ApplicationDbContext db,(string User,bool Admin) actor,int? id=null)
    {
        var sql=CurriculumSql+(id.HasValue ? " AND c.\"Id\"=@id" : "")+" ORDER BY p.\"Name\",c.\"Name\"";
        return Query(db,sql,r=>new QualityCurriculum(I(r,0),S(r,1),S(r,2),S(r,3),S(r,4),S(r,5),I(r,6),S(r,7)),("admin",actor.Admin?1:0),("user",actor.User),("id",id??0));
    }
    private async Task<T> Use<T>(ClaimsPrincipal principal,int? curriculumId,Func<ApplicationDbContext,(string User,bool Admin),QualityCurriculum?,Task<T>> run)
    {
        await using var scope=scopes.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var actor=await Actor(principal,scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
        QualityCurriculum? curriculum=null;
        if(curriculumId.HasValue)
            curriculum=(await Curricula(db,actor,curriculumId)).SingleOrDefault() ?? throw new UnauthorizedAccessException();
        return await run(db,actor,curriculum);
    }
    public Task<List<QualityCurriculum>> ListAsync(ClaimsPrincipal actor) => Use(actor,null,(db,a,_)=>Curricula(db,a));
    // Left joins deliberately retain departments and master program records without a curriculum.
    public Task<List<QualityDepartmentProgram>> DepartmentSetupAsync(ClaimsPrincipal actor)
        =>Use(actor,null,(db,a,_)=>Query(db,"""
            SELECT d."Id",d."Name",col."Name",p."Id",p."Code",p."Name",p."IsActive",
                (SELECT COUNT(*) FROM "CurriculumVersions" c WHERE c."AcademicProgramId"=p."Id" AND c."IsActive"=TRUE)
            FROM "Departments" d JOIN "Colleges" col ON col."Id"=d."CollegeId"
            LEFT JOIN "AcademicPrograms" p ON p."DepartmentId"=d."Id"
            WHERE d."IsActive"=TRUE AND col."IsActive"=TRUE
              AND (@admin=1 OR EXISTS(SELECT 1 FROM "DepartmentHeadAssignments" h
                    WHERE h."DepartmentId"=d."Id" AND h."UserId"=@user AND h."EndedAtUtc" IS NULL))
            ORDER BY col."Name",d."Name",p."Name",p."Code"
            """,r=>new QualityDepartmentProgram(I(r,0),S(r,1),S(r,2),r.IsDBNull(3)?null:I(r,3),S(r,4),S(r,5),
                !r.IsDBNull(6)&&Convert.ToBoolean(r.GetValue(6),CultureInfo.InvariantCulture),I(r,7)),
                ("admin",a.Admin?1:0),("user",a.User)));
    private static Task<List<QualityCatalogCourse>> Catalog(ApplicationDbContext db,int id) => Query(db,"""
        SELECT "SubjectCatalogId","SubjectCode","SubjectTitle","Units","YearLevel","Semester"
        FROM "SubjectCatalogs" WHERE "CurriculumVersionId"=@id AND "IsActive"=TRUE
        ORDER BY "YearLevel","Semester","SubjectCode","SubjectCatalogId"
        """,r=>new QualityCatalogCourse(I(r,0),S(r,1),S(r,2),S(r,3),S(r,4),S(r,5)),("id",id));
    public Task<List<QualityCatalogCourse>> CatalogAsync(ClaimsPrincipal actor,int id) => Use(actor,id,(db,a,c)=>Catalog(db,id));
    private static QualityPackage Parse(string json) => JsonSerializer.Deserialize<QualityPackage>(json) ?? throw new InvalidOperationException("Could not read package.");
    private static async Task<QualityState> Read(ApplicationDbContext db,int id)
    {
        var recent=await Query(db,"""
            SELECT "Revision","SavedUtc","ActorUserId","Note" FROM "StrideQualityRevisions"
            WHERE "CurriculumId"=@id ORDER BY "Revision" DESC LIMIT 30
            """,r=>new QualityHistory(I(r,0),S(r,1),S(r,2),S(r,3)),("id",id));
        var newest=await Query(db,"""
            SELECT "Revision","PackageJson" FROM "StrideQualityRevisions"
            WHERE "CurriculumId"=@id ORDER BY "Revision" DESC LIMIT 1
            """,r=>(Revision:I(r,0),Package:Parse(S(r,1))),("id",id));
        var baseline=await Query(db,"""
            SELECT "Revision","PackageJson" FROM "StrideQualityRevisions"
            WHERE "CurriculumId"=@id AND "Reviewed"=1 ORDER BY "Revision" DESC LIMIT 1
            """,r=>(Revision:I(r,0),Package:Parse(S(r,1))),("id",id));
        return new QualityState(newest.Count==0?0:newest[0].Revision,newest.Count==0?new QualityPackage():newest[0].Package,
            baseline.Count==0?null:baseline[0].Package,baseline.Count==0?0:baseline[0].Revision,recent);
    }
    public Task<QualityState> LoadAsync(ClaimsPrincipal actor,int id) => Use(actor,id,(db,a,c)=>Read(db,id));
    public Task<QualityState> SaveAsync(ClaimsPrincipal actor,int id,QualityPackage package,int expected,bool reviewed,string note)
        => Use(actor,id,async (db,a,c)=>{
            if(note is not null && note.Length>300) throw new InvalidOperationException("Revision notes must be 300 characters or fewer.");
            if(expected<0 || expected==int.MaxValue) throw new InvalidOperationException("Invalid revision.");
            if(reviewed && !a.Admin) throw new UnauthorizedAccessException("Only an administrator may record a reviewed package baseline.");
            if(reviewed && (QualityRules.Blank(package.ReviewReference)||QualityRules.Blank(note)))
                throw new InvalidOperationException("Provide the approved review reference and baseline note.");
            var catalog=await Catalog(db,id);
            Validate(package,catalog);
            package.SnapshotProgram=c!.Program;
            package.SnapshotCurriculum=c.Curriculum;
            package.SnapshotYear=c.EffectiveYear;
            package.SnapshotDepartment=c.Department;
            package.ReviewedGaps=reviewed?QualityRules.Readiness(package,catalog):new List<string>();
            var json=JsonSerializer.Serialize(package);
            if(json.Length>2_000_000) throw new InvalidOperationException("Package text is too large; use supporting-document references.");
            var count=await Command(db,"""
                INSERT INTO "StrideQualityRevisions" ("CurriculumId","Revision","PackageJson","Reviewed","SavedUtc","ActorUserId","Note")
                SELECT @id,@next,@json,@reviewed,@now,@user,@note
                WHERE COALESCE((SELECT MAX("Revision") FROM "StrideQualityRevisions" WHERE "CurriculumId"=@id),0)=@expected
                ON CONFLICT ("CurriculumId","Revision") DO NOTHING
                """,cmd=>cmd.ExecuteNonQueryAsync(),("id",id),("next",expected+1),("json",json),("reviewed",reviewed?1:0),("now",Now()),
                ("user",a.User),("note",(reviewed?"Reviewed baseline: ":"Draft: ")+(note??"").Trim()),("expected",expected));
            if(count!=1) throw new InvalidOperationException("Another session changed this package. Reload before saving.");
            return await Read(db,id);
        });
    private static void Validate(QualityPackage p,List<QualityCatalogCourse> catalog)
    {
        if(p.Courses.Count>300 || p.Outcomes.Count>50 || p.Indicators.Count>500 || p.Resources.Count>1000 || p.Cqi.Count>300)
            throw new InvalidOperationException("Package row limit exceeded.");
        if(p.Outcomes.Any(o=>QualityRules.Blank(o.Code) || o.Code.Length>30) || p.Outcomes.Select(o=>o.Code.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=p.Outcomes.Count)
            throw new InvalidOperationException("Every program outcome needs a unique code (maximum 30 characters).");
        if(p.Courses.Select(x=>x.Key).Distinct().Count()!=p.Courses.Count || p.Courses.Any(x=>QualityRules.Blank(x.Key)||QualityRules.Blank(x.Title)))
            throw new InvalidOperationException("Each course needs a unique key and title.");
        if(p.Courses.Where(x=>x.CatalogId!=0).GroupBy(x=>x.CatalogId).Any(g=>g.Count()>1))
            throw new InvalidOperationException("A catalog subject can be linked to only one course row.");
        if(p.Courses.Any(x=>x.CatalogId!=0 && !catalog.Any(c=>c.Id==x.CatalogId)))
            throw new InvalidOperationException("A course link is no longer in this active curriculum. Unlink it or refresh the catalog.");
        foreach(var course in p.Courses)
            if(course.Mapping.Any(m=>!p.Outcomes.Any(o=>o.Code==m.Key) || m.Value is not ("I" or "E" or "D")))
                throw new InvalidOperationException("Invalid or outdated outcome mapping. Review mapping after changing outcome codes.");
        if(p.Resources.Any(r=>r.Kind is not ("Library" or "Laboratory") || r.Required<0 || r.Available<0 || (!QualityRules.Blank(r.CourseKey)&&!p.Courses.Any(c=>c.Key==r.CourseKey))))
            throw new InvalidOperationException("Invalid resource row or course link.");
        if(p.Cqi.Any(q=>!p.Courses.Any(c=>c.Key==q.CourseKey) || q.ScoreThreshold<0 || q.ScoreThreshold>100 || q.Target<0 || q.Target>100 ||
            (q.Before!=null && (q.Before.ScoreThreshold!=q.ScoreThreshold || q.Before.Target!=q.Target)) ||
            (q.After!=null && (q.Before==null || q.After.ScoreThreshold!=q.ScoreThreshold || q.After.Target!=q.Target))))
            throw new InvalidOperationException("Each CQI row must link to a course and use thresholds between 0 and 100.");
    }
    public Task<List<QualityAssignment>> AssignmentsAsync(ClaimsPrincipal principal,int id) => Use(principal,id,(db,a,c)=>Query(db,"""
        SELECT DISTINCT t."FullName",t."FacultyPosition",o."SubjectCode",o."SubjectTitle",o."Term",o."SchoolYear"
        FROM "ClassOfferings" o JOIN "SubjectCatalogs" s ON s."SubjectCatalogId"=o."SubjectCatalogId"
        JOIN "TeacherProfiles" t ON t."Id"=o."TeacherProfileId"
        WHERE s."CurriculumVersionId"=@id ORDER BY t."FullName",o."SchoolYear",o."Term",o."SubjectCode",o."SubjectTitle",t."FacultyPosition"
        """,r=>new QualityAssignment(S(r,0),S(r,1),S(r,2),S(r,3),S(r,4),S(r,5)),("id",id)));
    public Task<List<QualityAssessment>> AssessmentsAsync(ClaimsPrincipal principal,int id) => Use(principal,id,(db,a,c)=>Query(db,"""
        SELECT o."ClassOfferingId",i."ComponentItemId",o."SubjectCode",o."SubjectTitle",o."CourseYearSection",
               o."Term",o."SchoolYear",i."Label"
        FROM "ClassOfferings" o JOIN "SubjectCatalogs" s ON s."SubjectCatalogId"=o."SubjectCatalogId"
        JOIN "GradingComponents" g ON g."ClassOfferingId"=o."ClassOfferingId"
        JOIN "ComponentItems" i ON i."GradingComponentId"=g."GradingComponentId"
        WHERE s."CurriculumVersionId"=@id AND i."IsApproved"=TRUE AND i."IsMaxScoreConfirmed"=TRUE
        ORDER BY o."SchoolYear" DESC,o."Term",o."SubjectCode",o."CourseYearSection",i."OrderNo",i."ComponentItemId"
        """,r=>new QualityAssessment(I(r,0),I(r,1),S(r,2),S(r,3),S(r,4),S(r,5),S(r,6),S(r,7)),("id",id)));
    public Task<QualityResult> CaptureAsync(ClaimsPrincipal principal,int id,int catalogId,int itemId,decimal scoreThreshold,decimal target)
        => Use(principal,id,async (db,a,c)=>{
            if(scoreThreshold<0 || scoreThreshold>100 || target<0 || target>100 || catalogId<=0) throw new InvalidOperationException("Invalid capture setup.");
            var items=await Query(db,"""
                SELECT o."ClassOfferingId",o."SubjectCode",o."CourseYearSection",o."Term",o."SchoolYear",i."Label"
                FROM "ClassOfferings" o JOIN "SubjectCatalogs" s ON s."SubjectCatalogId"=o."SubjectCatalogId"
                JOIN "GradingComponents" g ON g."ClassOfferingId"=o."ClassOfferingId"
                JOIN "ComponentItems" i ON i."GradingComponentId"=g."GradingComponentId"
                WHERE s."CurriculumVersionId"=@id AND s."SubjectCatalogId"=@catalog AND i."ComponentItemId"=@item
                  AND i."IsApproved"=TRUE AND i."IsMaxScoreConfirmed"=TRUE
                """,r=>(ClassId:I(r,0),Label:$"{S(r,1)} • {S(r,2)} • {S(r,3)} {S(r,4)} • {S(r,5)} [class {I(r,0)}, item {itemId}]"),("id",id),("catalog",catalogId),("item",itemId));
            var item=items.SingleOrDefault();
            if(item.ClassId==0) throw new InvalidOperationException("Select an approved, maximum-confirmed assessment belonging to the linked catalog course.");
            var rows=await Query(db,"""
                SELECT r."Id",r."MaximumScore",COALESCE(
                  (SELECT c."FinalRawScore" FROM "AssessmentScoreCorrections" c WHERE c."AssessmentScoreRecordId"=r."Id"
                    ORDER BY c."CorrectionNumber" DESC LIMIT 1),r."FinalRawScore")
                FROM "Enrollments" e LEFT JOIN "AssessmentScoreRecords" r
                ON r."EnrollmentId"=e."EnrollmentId" AND r."ClassOfferingId"=e."ClassOfferingId" AND r."ComponentItemId"=@item
                WHERE e."ClassOfferingId"=@class
                """,r=>(Recorded:!r.IsDBNull(0),Max:S(r,1),Score:S(r,2)),("item",itemId),("class",item.ClassId));
            int scored=0,attained=0,invalid=0;
            foreach(var row in rows.Where(x=>x.Recorded))
            {
                if(!decimal.TryParse(row.Max,NumberStyles.Number,CultureInfo.InvariantCulture,out var max) ||
                   !decimal.TryParse(row.Score,NumberStyles.Number,CultureInfo.InvariantCulture,out var score) || max<=0 || score<0 || score>max)
                { invalid++; continue; }
                scored++;
                if(score/max*100m>=scoreThreshold) attained++;
            }
            return new QualityResult(item.Label,rows.Count,scored,attained,invalid,scoreThreshold,target,Now());
        });
    public Task<(QualityCurriculum Curriculum,QualityPackage Package,int Revision,bool Reviewed,string SavedUtc)> ExportAsync(ClaimsPrincipal principal,int id,int revision)
        => Use(principal,id,async (db,a,c)=>{
            var list=await Query(db,"""
                SELECT "Revision","PackageJson","Reviewed","SavedUtc" FROM "StrideQualityRevisions"
                WHERE "CurriculumId"=@id AND "Revision"=@revision
                """,r=>(c!,Parse(S(r,1)),I(r,0),I(r,2)==1,S(r,3)),("id",id),("revision",revision));
            if(list.Count!=1) throw new InvalidOperationException("Save the package before exporting.");
            return list[0];
        });
}
