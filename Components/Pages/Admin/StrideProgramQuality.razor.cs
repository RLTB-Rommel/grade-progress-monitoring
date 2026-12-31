using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using System.IO;
using System.IO.Compression;
using System.Text;
using GradeProgressMonitoring.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace GradeProgressMonitoring.Components.Pages.Admin;

public partial class StrideProgramQuality
{
    [Inject] private StrideQualityService Service { get; set; } = default!;
    [Inject] private AuthenticationStateProvider Auth { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ILogger<StrideProgramQuality> Logger { get; set; } = default!;
    private readonly string[] tabs={"Overview","Program profile","Outcomes","Courses & syllabi","Curriculum map","Faculty & resources","CQI evidence"};
    private string tab="Overview",courseKey="",note="",year1="",year2="";
    private bool busy,error,confirmImport,confirmReview,isAdmin;
    private string? message;
    private int chosen,linkId;
    private string specKey="",resourceSearch="";
    private int dashboardDepartmentId;
    private int resourceLimit=30;
    private List<DepartmentQualityRow> dashboard=new();
    private List<QualityDepartmentProgram> departmentSetup=new();
    private bool dashboardLoaded,showPilot;
    private readonly HashSet<int> batchIds=new();
    private bool batchReviewedOnly,reportReviewedOnly;
    private QualityReportKind reportKind=QualityReportKind.FullPackage;
    private string reportCourseKey="";
    private QualityPackage? ReportSnapshot=>reportReviewedOnly?state?.Baseline:state?.Draft;
    private int ReportRevision=>reportReviewedOnly?(state?.BaselineRevision??0):(state?.Revision??0);
    private bool IndividualCourseReport=>reportKind is QualityReportKind.CourseSpecifications or QualityReportKind.Syllabi;
    private void ResetReportCourse()
    {
        reportCourseKey="";
        if(reportKind==QualityReportKind.SourceSpecifications && (ReportSnapshot?.ReferenceSpecifications.Count??0)==0)
            reportKind=QualityReportKind.FullPackage;
    }
    private void ToggleBatch(int id,bool selected){if(selected)batchIds.Add(id);else batchIds.Remove(id);}
    private void SelectAllBatch(){batchIds.Clear();foreach(var row in dashboard.Where(r=>r.Revision>0))batchIds.Add(row.Curriculum.Id);}
    private int BatchEligibleCount=>dashboard.Count(r=>batchIds.Contains(r.Curriculum.Id)&&(batchReviewedOnly?r.BaselineRevision:r.Revision)>0);
    private sealed record PilotProgram(string Code,string Name,string Reference);
    private static readonly PilotProgram[] pilotPrograms={
        new("BET-EET","Bachelor of Engineering Technology major in Electrical Engineering Technology","BET-EET reference available"),
        new("BET-ICET","Bachelor of Engineering Technology major in Instrumentation & Control Engineering Technology","BET-ICET reference available"),
        new("BET-RT","Bachelor of Engineering Technology, major in Railway Technology","Official program package needed"),
        new("BET-MECT","Bachelor of Engineering Technology, major in Mechatronics Technology","Official program package needed")
    };
    private IEnumerable<QualityDepartmentProgram> CurrentDepartmentPrograms=>departmentSetup.Where(p=>p.DepartmentId==dashboardDepartmentId&&p.ProgramId.HasValue);
    private bool IsElectricalDepartment=>departmentSetup.Any(p=>p.DepartmentId==dashboardDepartmentId&&
        (NormalizeLabel(p.Department) is "ELECTRICALENGINEERINGTECHNOLOGY" or "ELECTRICALENGINEERINGTECHNOLOGYDEPARTMENT" or "EET"));
    private List<QualityDepartmentProgram> PilotMatches(PilotProgram pilot)
        =>CurrentDepartmentPrograms.Where(p=>NormalizeLabel(p.Code)==NormalizeLabel(pilot.Code)||NormalizeLabel(p.Code)==NormalizeLabel(pilot.Code)+"M"||NormalizeLabel(p.Name)==NormalizeLabel(pilot.Name)).ToList();
    private static string ProgramSetupStatus(QualityDepartmentProgram p)=>!p.Active?"Inactive program — review record":p.ActiveCurricula==0?"Registered — curriculum version needed": $"{p.ActiveCurricula} active curriculum version(s)";
    private string PilotStatus(PilotProgram pilot)
    {
        var matches=PilotMatches(pilot);
        if(matches.Count==0)return "Not registered in selected department";
        if(matches.Count>1)return "Multiple matching records — review";
        return ProgramSetupStatus(matches[0]);
    }
    private sealed record DepartmentQualityRow(QualityCurriculum Curriculum, int Revision, int BaselineRevision,
        int CatalogCount,int DraftCourses,int LinkedCourses,int IncompleteCourses,int ReadinessIssues,
        int ResourceShortages,int CompleteEvidence,int CqiRecords,string Reference);
    private QualityState? state;
    private QualityPackage? draft;
    private QualityCurriculum? current;
    private List<QualityCurriculum> curricula=new();
    private List<QualityCatalogCourse> catalog=new();
    private List<QualityAssessment> assessments=new();
    private readonly Dictionary<string,int> selectedItems=new();
    protected override Task OnInitializedAsync()=>LoadListAsync();
    private async Task<ClaimsPrincipal> Actor() => (await Auth.GetAuthenticationStateAsync()).User;
    private static QualityPackage Clone(QualityPackage p)=>JsonSerializer.Deserialize<QualityPackage>(JsonSerializer.Serialize(p))!;
    private async Task Run(Func<Task> operation)
    {
        if(busy)return;
        busy=true;error=false;message=null;
        try { await operation(); }
        catch(UnauthorizedAccessException){state=null;draft=null;current=null;catalog.Clear();assessments.Clear();dashboard.Clear();batchIds.Clear();departmentSetup.Clear();dashboardLoaded=false;error=true;message="This program is no longer available to your account. Refresh the workspace list.";}
        catch(InvalidOperationException ex){error=true;message=ex.Message;}
        catch(Exception ex){Logger.LogError(ex,"STRIDE program package operation failed");error=true;message="The operation could not be completed. Check the application log and retry.";}
        finally{busy=false;}
    }
    private Task LoadListAsync()=>Run(async()=>{
        var actor=await Actor();
        curricula=await Service.ListAsync(actor);
        departmentSetup=await Service.DepartmentSetupAsync(actor);
        dashboard.Clear();batchIds.Clear();dashboardLoaded=false;
        var departments=departmentSetup.Select(c=>c.DepartmentId).Distinct().ToList();
        if(!departments.Contains(dashboardDepartmentId))
        {
            var eet=departmentSetup.Where(p=>(NormalizeLabel(p.Department) is "ELECTRICALENGINEERINGTECHNOLOGY" or "ELECTRICALENGINEERINGTECHNOLOGYDEPARTMENT" or "EET")).Select(p=>p.DepartmentId).Distinct().ToList();
            dashboardDepartmentId=departments.Count==1?departments[0]:eet.Count==1?eet[0]:0;
            showPilot=false;
        }
        isAdmin=actor.IsInRole("Admin");
        if(current!=null && !curricula.Any(c=>c.Id==current.Id)){state=null;draft=null;current=null;}
        if(!curricula.Any(c=>c.Id==chosen))chosen=curricula.Count==1?curricula[0].Id:0;
    });
    private Task OpenAsync()=>Run(async()=>{
        var selected=curricula.SingleOrDefault(c=>c.Id==chosen)??throw new InvalidOperationException("Select an active curriculum.");
        var actor=await Actor();
        var loaded=await Service.LoadAsync(actor,selected.Id);
        var courses=await Service.CatalogAsync(actor,selected.Id);
        current=selected;state=loaded;draft=Clone(loaded.Draft);catalog=courses;reportReviewedOnly=false;reportKind=QualityReportKind.FullPackage;ResetReportCourse();
        assessments=new();selectedItems.Clear();
        tab="Overview";courseKey="";specKey="";note="";confirmImport=false;confirmReview=false;resourceSearch="";resourceLimit=30;
        var years=draft.AssignmentSchoolYears.Split(" | ",StringSplitOptions.None);
        year1=years.Length>0?years[0]:"";year2=years.Length>1?years[1]:"";
        message="Workspace loaded. Save before leaving.";
    });
    private static string NormalizeLabel(string? value)=>new string((value??"").Replace("&"," and ").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    private static string ReferenceName(QualityCurriculum c)
    {
        var code=NormalizeLabel(c.ProgramCode);
        var name=NormalizeLabel(c.Program);
        if(code is "BETICET" or "BETICETM" or "ICET" || name.EndsWith("INSTRUMENTATIONANDCONTROLENGINEERINGTECHNOLOGY",StringComparison.Ordinal) || name.EndsWith("INSTRUMENTATIONCONTROLENGINEERINGTECHNOLOGY",StringComparison.Ordinal)) return "BET-ICET";
        if(code is "BETEET" or "BETEETM" or "EET" || name.EndsWith("ELECTRICALENGINEERINGTECHNOLOGY",StringComparison.Ordinal)) return "BET-EET";
        return "";
    }
    private string CurrentReference=>current is null?"":ReferenceName(current);
    private bool CanImport => state?.Revision==0 && draft is not null
        && JsonSerializer.Serialize(draft)==JsonSerializer.Serialize(new QualityPackage()) && CurrentReference.Length>0;
    private void ImportReference()
    {
        if(!CanImport||!confirmImport)return;
        var reference=CurrentReference;
        draft=reference=="BET-ICET"?StrideQualityIcetReference.Load():StrideQualityReference.BetEet();
        confirmImport=false;confirmReview=false;resourceSearch="";resourceLimit=30;
        message=$"{reference} reference loaded as an unverified draft. Verify the original, review source discrepancies and link courses to the current catalog, then save.";error=false;
    }
    private async Task OpenDashboardCourseAsync(int id)
    {
        chosen=id;
        await OpenAsync();
    }
    private void ChangeDashboardDepartment(ChangeEventArgs e)
    {
        dashboardDepartmentId=int.TryParse(e.Value?.ToString(),out var id)?id:0;
        dashboard.Clear();batchIds.Clear();dashboardLoaded=false;showPilot=false;
    }
    private Task LoadDashboardAsync()=>Run(async()=>{
        if(dashboardDepartmentId==0)throw new InvalidOperationException("Select a department first.");
        var actor=await Actor();
        var currentCurricula=await Service.ListAsync(actor);
        var freshSetup=await Service.DepartmentSetupAsync(actor);
        if(!freshSetup.Any(p=>p.DepartmentId==dashboardDepartmentId))throw new UnauthorizedAccessException();
        curricula=currentCurricula;departmentSetup=freshSetup;
        var scoped=currentCurricula.Where(c=>c.DepartmentId==dashboardDepartmentId).ToList();
        var rows=new List<DepartmentQualityRow>();
        foreach(var c in scoped)
        {
            var st=await Service.LoadAsync(actor,c.Id);
            var cat=await Service.CatalogAsync(actor,c.Id);
            var p=st.Draft;
            rows.Add(new DepartmentQualityRow(c,st.Revision,st.BaselineRevision,cat.Count,p.Courses.Count,
                p.Courses.Count(x=>x.CatalogId!=0&&cat.Any(y=>y.Id==x.CatalogId)),
                p.Courses.Count(QualityRules.HasGaps),QualityRules.Readiness(p,cat).Count,
                p.Resources.Count(r=>r.Gap>0),p.Cqi.Count(q=>q.Before?.Complete==true),p.Cqi.Count,ReferenceName(c)));
        }
        dashboard=rows;dashboardLoaded=true;SelectAllBatch();
        message="Department overview refreshed from registered programs and saved program workspaces.";
    });
    private Task LinkExactCatalogAsync()=>Run(async()=>{
        if(current==null||draft==null)return;
        catalog=await Service.CatalogAsync(await Actor(),current.Id);
        int matches=0;
        foreach(var c in draft.Courses.Where(x=>x.CatalogId==0 && !QualityRules.Blank(x.Code)))
        {
            var same=catalog.Where(a=>NormalizeLabel(a.Code)==NormalizeLabel(c.Code)).ToList();
            if(same.Count!=1 || NormalizeLabel(same[0].Title)!=NormalizeLabel(c.Title))continue;
            if(draft.Courses.Count(x=>NormalizeLabel(x.Code)==NormalizeLabel(c.Code))!=1)continue;
            if(draft.Courses.Any(x=>x.CatalogId==same[0].Id))continue;
            if(draft.Cqi.Any(q=>q.CourseKey==c.Key&&q.Before!=null))continue;
            FillCatalog(c,same[0]);matches++;
        }
        message=$"{matches} unique code-and-title matches linked. Other entries remain unlinked for manual review. Save the draft to persist changes.";
        confirmReview=false;
    });
    private void ApplySpecification(QualityCourse course)
    {
        if(draft==null)return;
        var source=draft.ReferenceSpecifications.SingleOrDefault(s=>s.Key==specKey);
        if(source==null)return;
        bool changed=false;
        if(QualityRules.Blank(course.Description)&&!QualityRules.Blank(source.Description)){course.Description=source.Description;changed=true;}
        if(QualityRules.Blank(course.CourseOutcomes)&&!QualityRules.Blank(source.CourseOutcomes)){course.CourseOutcomes=source.CourseOutcomes;changed=true;}
        if(QualityRules.Blank(course.Outline)&&!QualityRules.Blank(source.Outline)){course.Outline=source.Outline;changed=true;}
        if(QualityRules.Blank(course.SourceOutcomeLinks)&&!QualityRules.Blank(source.SourceOutcomeLinks)){course.SourceOutcomeLinks=source.SourceOutcomeLinks;changed=true;}
        if(changed)
        {
            var reference="Annex III source: "+source.Title+" (review applicability to lecture/laboratory component)";
            course.SpecificationReference=QualityRules.Blank(course.SpecificationReference)?reference:course.SpecificationReference+"; "+reference;
        }
        message=changed?"Blank fields filled from the selected source specification. Verify its applicability. Catalog metadata, prerequisites and I/E/D mappings were not changed.":"No blank specification fields were available to fill.";
        confirmReview=false;
    }
    private IEnumerable<QualityResource> FilterResources(QualityPackage p)
    {
        var term=resourceSearch.Trim();
        return p.Resources.Where(r=>term.Length==0||r.Name.Contains(term,StringComparison.OrdinalIgnoreCase)||r.Reference.Contains(term,StringComparison.OrdinalIgnoreCase)||r.Kind.Contains(term,StringComparison.OrdinalIgnoreCase));
    }
    private void AddResource(string kind)
    {
        if(draft==null)return;
        draft.Resources.Insert(0,new QualityResource{Kind=kind});
        resourceSearch="";resourceLimit=30;
    }
    private void AddOutcome()
    {
        if(draft is null)return;
        var i=1;while(draft.Outcomes.Any(o=>o.Code.Equals("PO"+i,StringComparison.OrdinalIgnoreCase)))i++;
        draft.Outcomes.Add(new QualityOutcome{Code="PO"+i});
    }
    private void AddCourse()
    {
        if(draft is null)return;
        var course=new QualityCourse{Title="New course"};
        draft.Courses.Add(course);EditCourse(course);
    }
    private void EditCourse(QualityCourse c){courseKey=c.Key;linkId=c.CatalogId;specKey="";}
    private void RemoveCourse(QualityCourse c)
    {
        if(draft is null||draft.Resources.Any(r=>r.CourseKey==c.Key)||draft.Cqi.Any(q=>q.CourseKey==c.Key))return;
        draft.Courses.Remove(c);courseKey="";linkId=0;
    }
    private static void FillCatalog(QualityCourse c,QualityCatalogCourse source)
    {
        c.CatalogId=source.Id;c.Code=source.Code;c.Title=source.Title;c.Units=source.Units;c.Year=source.Year;c.Term=source.Term;
    }
    private void ApplyLink(QualityCourse c)
    {
        if(draft==null||draft.Cqi.Any(q=>q.CourseKey==c.Key&&q.Before!=null))return;
        if(linkId==0){c.CatalogId=0;return;}
        var found=catalog.FirstOrDefault(a=>a.Id==linkId);
        if(found==null||draft.Courses.Any(x=>x.Key!=c.Key&&x.CatalogId==linkId)){message="Catalog subject unavailable or already linked.";error=true;return;}
        FillCatalog(c,found);
    }
    private Task SyncCatalogAsync()=>Run(async()=>{
        if(current==null||draft==null)return;
        catalog=await Service.CatalogAsync(await Actor(),current.Id);
        int count=0,skipped=0;
        foreach(var source in catalog)
        {
            if(draft.Courses.Any(c=>c.CatalogId==source.Id))continue;
            // Exact title match is a suggestion only. Leave possible matches for the user.
            if(draft.Courses.Any(c=>c.CatalogId==0 && (string.Equals(c.Title.Trim(),source.Title.Trim(),StringComparison.OrdinalIgnoreCase)||(!QualityRules.Blank(c.Code)&&string.Equals(c.Code.Trim(),source.Code.Trim(),StringComparison.OrdinalIgnoreCase)))))
            {skipped++;continue;}
            var c=new QualityCourse();FillCatalog(c,source);draft.Courses.Add(c);count++;
        }
        message=$"{count} active catalog course(s) added. {skipped} possible matches left for manual linking. Existing course specifications were not changed.";
    });
    private void SetMapping(QualityCourse c,string code,string value)
    { if(value is "I" or "E" or "D")c.Mapping[code]=value;else c.Mapping.Remove(code); }
    private Task CaptureFacultyAsync()=>Run(async()=>{
        if(current==null||draft==null)return;
        if(string.IsNullOrWhiteSpace(year1)||string.IsNullOrWhiteSpace(year2)||year1.Trim()==year2.Trim())
            throw new InvalidOperationException("Enter two distinct school years as recorded in class offerings.");
        var data=await Service.AssignmentsAsync(await Actor(),current.Id);
        draft.AssignmentSnapshot=data.Where(a=>a.Year.Trim()==year1.Trim()||a.Year.Trim()==year2.Trim()).ToList();
        draft.AssignmentSchoolYears=year1.Trim()+" | "+year2.Trim();
        draft.AssignmentCapturedUtc=DateTimeOffset.UtcNow.ToString("O");
        message=draft.AssignmentSnapshot.Count==0?"No linked historical assignments were found for those school years. Verify the school-year values and catalog links.":$"Captured {draft.AssignmentSnapshot.Count} class-assignment rows. Verify the faculty list and save.";
    });
    private Task RefreshAssessmentsAsync()=>Run(async()=>{
        if(current==null)return;
        assessments=await Service.AssessmentsAsync(await Actor(),current.Id);
        selectedItems.Clear();
        message=assessments.Count==0?"No approved, maximum-confirmed assessments linked to this curriculum were found.":$"{assessments.Count} eligible assessment item(s) loaded.";
    });
    private int GetItem(string key)=>selectedItems.TryGetValue(key,out var i)?i:0;
    private void SelectItem(string key,string? value){selectedItems[key]=int.TryParse(value,out var i)?i:0;}
    private void ResetCapture(QualityCqi q){q.Before=null;q.After=null;confirmReview=false;}
    private Task CaptureAsync(QualityCqi q,bool followup)=>Run(async()=>{
        if(current==null||draft==null)return;
        var c=draft.Courses.SingleOrDefault(x=>x.Key==q.CourseKey);
        if(c==null||c.CatalogId==0||QualityRules.Blank(q.Outcome))throw new InvalidOperationException("Link a catalog course and describe the specific outcome or alignment evidence first.");
        if(followup&&(q.Before==null||QualityRules.Blank(q.Action)))throw new InvalidOperationException("Capture a baseline and record an intervention first.");
        if(!followup&&q.Before!=null)throw new InvalidOperationException("Clear the previous draft capture first.");
        var result=await Service.CaptureAsync(await Actor(),current.Id,c.CatalogId,GetItem(q.Key),q.ScoreThreshold,q.Target);
        if(followup)q.After=result;else q.Before=result;
        confirmReview=false;
        message="Evidence captured. Review missing scores and assessment comparability, then save the draft.";
    });
    private Task SaveDraftAsync()=>SaveAsync(false);
    private Task SaveReviewedAsync()=>SaveAsync(true);
    private Task SaveAsync(bool reviewed)=>Run(async()=>{
        if(current==null||draft==null||state==null)return;
        if(reviewed&&!confirmReview)throw new InvalidOperationException("Confirm the review before recording a baseline.");
        state=await Service.SaveAsync(await Actor(),current.Id,draft,state.Revision,reviewed,note);
        draft=Clone(state.Draft);ResetReportCourse();note="";confirmReview=false;confirmImport=false;dashboard.Clear();batchIds.Clear();dashboardLoaded=false;
        message=reviewed?$"Reviewed baseline {state.Revision} saved.":$"Draft revision {state.Revision} saved.";
    });
    private Task DownloadLatestAsync()=>state is null?Task.CompletedTask:DownloadAsync(state.Revision);
    private static string FileCode(string? code)=>new string((code??"").Where(c=>char.IsAsciiLetterOrDigit(c)||c=='-').Take(40).ToArray());
    private async Task DownloadBytesAsync(string name,byte[] bytes,string mime)
    {
        using var stream=new MemoryStream(bytes);
        using var reference=new DotNetStreamReference(stream);
        await using var module=await JS.InvokeAsync<IJSObjectReference>("import","./js/stride-quality.js");
        await module.InvokeVoidAsync("downloadFile",name,reference,mime);
    }
    private Task DownloadAsync(int revision)=>Run(async()=>{
        if(current==null||revision<=0)return;
        var snapshot=await Service.ExportAsync(await Actor(),current.Id,revision);
        var bytes=StrideQualityWord.Generate(snapshot.Curriculum,snapshot.Package,snapshot.Revision,snapshot.Reviewed,snapshot.SavedUtc);
        await DownloadBytesAsync($"STRIDE-{FileCode(snapshot.Curriculum.ProgramCode)}-{current.Id}-Revision-{revision}.docx",bytes,"application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        message="Word export created from the saved revision. Review and attach required supporting documents. Use Word's Save As PDF if needed.";
    });
    private Task DownloadReportAsync()=>Run(async()=>{
        if(current==null||ReportRevision<=0)throw new InvalidOperationException("Save a revision before exporting.");
        var revision=ReportRevision;
        var kind=reportKind;
        var selectedKey=IndividualCourseReport?reportCourseKey:null;
        var snapshot=await Service.ExportAsync(await Actor(),current.Id,revision);
        if(reportReviewedOnly&&!snapshot.Reviewed)throw new InvalidOperationException("A reviewed baseline is required.");
        var bytes=StrideQualityWord.Generate(snapshot.Curriculum,snapshot.Package,snapshot.Revision,snapshot.Reviewed,snapshot.SavedUtc,kind,selectedKey);
        var course=string.IsNullOrWhiteSpace(selectedKey)?"":("-"+FileCode(snapshot.Package.Courses.Single(c=>c.Key==selectedKey).Code));
        await DownloadBytesAsync($"STRIDE-{FileCode(snapshot.Curriculum.ProgramCode)}-{current.Id}-{kind}{course}-R{revision}.docx",bytes,"application/vnd.openxmlformats-officedocument.wordprocessingml.document");
        message="Word document generated from the selected saved revision. Verify the contents and complete missing inputs before submission.";
    });
    private Task DownloadBatchAsync()=>Run(async()=>{
        var selected=dashboard.Where(r=>batchIds.Contains(r.Curriculum.Id)).ToList();
        if(selected.Count==0||BatchEligibleCount==0)throw new InvalidOperationException("Select at least one curriculum with an eligible saved revision.");
        if(selected.Count>20)throw new InvalidOperationException("Select up to 20 curriculum workspaces per download.");
        var actor=await Actor();
        var index=new StringBuilder("STRIDE — Department program packages\r\nSaved snapshots only. Verify the contents and required academic approvals.\r\n");
        int count=0;
        long total=0;
        using var output=new MemoryStream();
        using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            foreach(var row in selected)
            {
                int revision=batchReviewedOnly?row.BaselineRevision:row.Revision;
                if(revision<=0){index.AppendLine($"SKIPPED: {row.Curriculum.ProgramCode} / {row.Curriculum.Curriculum} — no eligible saved revision.");continue;}
                var snapshot=await Service.ExportAsync(actor,row.Curriculum.Id,revision);
                if(batchReviewedOnly&&!snapshot.Reviewed)throw new InvalidOperationException("A selected baseline is not reviewed. Refresh the department overview.");
                var bytes=StrideQualityWord.Generate(snapshot.Curriculum,snapshot.Package,snapshot.Revision,snapshot.Reviewed,snapshot.SavedUtc);
                total+=bytes.LongLength;
                if(total>50L*1024*1024)throw new InvalidOperationException("Batch exceeds 50 MB. Select fewer workspaces.");
                var name=$"STRIDE-{FileCode(snapshot.Curriculum.ProgramCode)}-{row.Curriculum.Id}-R{revision}.docx";
                var entry=zip.CreateEntry(name,CompressionLevel.NoCompression);
                using(var destination=entry.Open())destination.Write(bytes,0,bytes.Length);
                count++;
                index.AppendLine($"{name} | {snapshot.Curriculum.Curriculum} | {(snapshot.Reviewed?"Reviewed internal baseline":"Working draft")} | Saved UTC: {snapshot.SavedUtc}");
            }
            if(count==0)throw new InvalidOperationException("There are no eligible saved revisions.");
            using var writer=new StreamWriter(zip.CreateEntry("README.txt").Open(),new UTF8Encoding(false));
            writer.Write(index.ToString());
        }
        await DownloadBytesAsync($"STRIDE-Department-{dashboardDepartmentId}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.zip",output.ToArray(),"application/zip");
        message=$"{count} Word program package(s) generated in one ZIP. See README.txt for revision details and skipped selections.";
    });
}
