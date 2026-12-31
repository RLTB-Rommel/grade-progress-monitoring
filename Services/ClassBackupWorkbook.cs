using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml;
using GradeProgressMonitoring.Models;
using static GradeProgressMonitoring.Services.TeacherAssessmentService;

namespace GradeProgressMonitoring.Services
{
    // Writes a genuine multi-sheet XLSX without adding a runtime package.
    // Only generated formulas are emitted as formulas; all supplied text is inline text.
    public static class ClassBackupWorkbook
    {
        private sealed record Formula(string Text);
        private sealed record DateCell(DateTime Value);
        private sealed record Sheet(string Name, List<object?[]> Rows, int Freeze = 1);
        private sealed record Slot(BackupItem Item, string Ref);
        private const string Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string Rels = "http://schemas.openxmlformats.org/package/2006/relationships";
        private const string OfficeRels = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static string N(decimal n) => n.ToString(CultureInfo.InvariantCulture);
        private static string Q(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        private static string Col(int n)
        {
            string s = "";
            while (n > 0) { n--; s = (char)('A' + n % 26) + s; n /= 26; }
            return s;
        }
        private static string C(int col, int row) => Col(col) + row.ToString(CultureInfo.InvariantCulture);
        private static object?[] Row(params object?[] cells) => cells;
        private static DateCell? PH(DateTimeOffset? time) => time.HasValue ? new(time.Value.ToOffset(TimeSpan.FromHours(8)).DateTime) : null;
        private static string Or(IEnumerable<string> tests) => tests.Any() ? "OR(" + string.Join(",", tests) + ")" : "FALSE";
        private static string Add(IEnumerable<string> exprs) => exprs.Any() ? "(" + string.Join("+", exprs) + ")" : "0";
        private static string NumOrZero(string cell) => $"IF(ISNUMBER({cell}),{cell},0)";
        private static string Present(string cell, decimal weight) => $"IF(ISNUMBER({cell}),{N(weight)},0)";
        private static string ValidScore(string cell, decimal max) =>
            $"IF({cell}=\"\",TRUE,IF(ISNUMBER({cell}),AND({cell}>=0,{cell}<={N(max)},ROUND({cell},2)={cell}),FALSE))";
        private static string Guard(string cell, string result) => $"IF(ISERROR({cell}),NA(),{result})";
        private static string Ratio(string amount, string possible) => $"IF({possible}=0,\"\",{amount}/{possible})";

        public static byte[] Build(BackupPayload p)
        {
            var config = p.ConfigurationJson is null ? null : JsonSerializer.Deserialize<GradingConfigurationDefinition>(p.ConfigurationJson);
            var rules = config?.Components.Where(c => c.IsEnabled).ToList() ?? new List<ComponentGradingRule>();
            var gradeByStudent = p.Grades.ToDictionary(g => g.EnrollmentId);
            var scoreByKey = p.CurrentScores.ToDictionary(s => (s.EnrollmentId, s.ItemId), s => s.Score);
            var eligible = p.Items.Where(i => i.Eligible).ToList();
            if ((long)eligible.Count * p.Roster.Count > 30000)
                throw new InvalidOperationException("Class workbook exceeds the supported 30,000 assessment rows.");
            var names = p.Items.GroupBy(i => i.Type).ToDictionary(g => g.Key, g => g.First().ComponentName);
            string Name(ComponentType type) => names.GetValueOrDefault(type, type.ToString());
            int criterionCount = eligible.Select(i => i.Rule?.EntryMode == AssessmentEntryMode.Rubric ? i.Rule.RubricCriteria.Count : 0).DefaultIfEmpty(0).Max();

            var readme = new Sheet("Instructions", new() {
                Row("ASCEND 2.0 — CONFIDENTIAL"),
                Row(p.Class.SubjectCode, p.Class.SubjectTitle, p.Class.Section, p.Class.Term, p.Class.SchoolYear),
                Row("Approved revision", p.RevisionNumber, "Class ID", p.Class.ClassId),
                Row("Recorded grades is the verified export-time snapshot. Do not edit it."),
                Row("Offline gradebook recalculates from Score entry. Edit Direct score OR rubric scores and Submitted (PH time) only."),
                Row("Rubric criterion names/maxima are in Rubrics; Assessment setup lists deadlines, eligibility and weights."),
                Row("Only assessments confirmed and eligible at export are editable. Establish new assessments or change approved rules online."),
                Row("Blank scores are ungraded; explicit zero counts. Incomplete or invalid inputs are blank or show Excel errors; resolve errors before reporting."),
                Row("Dates must be real Excel date/time values in Philippine time. Record actual submission times. Do not invent submission dates."),
                Row("Late cutoff uses calendar days, same-day after cutoff is day 1. Beyond approved deduction days = zero."),
                Row("Attendance and participation are separate reference evidence; numerical attendance grading is not available in the current engine."),
                Row("Offline calculations are provisional and not automatically uploaded. Excel floating-point precision can differ at exact grade thresholds; verify on return."),
                Row("Students with invalid or legacy grade evidence are marked REVIEW and excluded from offline calculation until resolved."),
                Row("Do not add, remove or sort individual spreadsheet cells: formula references correspond to fixed assessment rows."),
                Row("Encrypted/restricted local storage recommended. Do not email unprotected student records."),
                Row("Legacy evidence present", p.HasLegacyEvidence ? "YES — refer to original system; not restored" : "No"),
                Row("Live recovery uses the unmodified .gpmsbackup; Excel edits do not update that file.")
            });

            var scoreRows = new List<object?[]> {
                Row(new object?[] {"Student no", "Student name", "Component", "Assessment", "Maximum", "Direct score", "Submitted (PH time)"}
                    .Concat(Enumerable.Range(1,criterionCount).Select(i => (object?)("Criterion " + i)))
                    .Concat(new object?[] {"Earned", "Days late", "Deduction", "Net score", "Encoding state", "Item ID"}).ToArray())
            };
            int earnedCol = 8 + criterionCount, lateCol = earnedCol + 1, deductionCol = earnedCol + 2, netCol = earnedCol + 3;
            var slots = new Dictionary<int, List<Slot>>();
            foreach (var student in p.Roster)
            {
                var studentSlots = new List<Slot>();
                slots[student.EnrollmentId] = studentSlots;
                if (gradeByStudent[student.EnrollmentId].Grade is null) continue;
                foreach (var item in eligible)
                {
                    var rule = item.Rule!;
                    scoreByKey.TryGetValue((student.EnrollmentId, item.ItemId), out var saved);
                    int row = scoreRows.Count + 1;
                    string direct = C(6,row), submitted = C(7,row), earned = C(earnedCol,row), late = C(lateCol,row), deduction = C(deductionCol,row);
                    var rubric = saved is null ? null : AssessmentScoreRecordRules.ReadRubric(saved);
                    var inputs = new object?[criterionCount];
                    var refs = new List<string>();
                    var checks = new List<string>();
                    if (rule.EntryMode == AssessmentEntryMode.Rubric)
                    {
                        checks.Add($"{direct}=\"\"");
                        for (int i = 0; i < rule.RubricCriteria.Count; i++)
                        {
                            string cell = C(8+i,row);
                            refs.Add(cell); checks.Add(ValidScore(cell, rule.RubricCriteria[i].MaximumPoints));
                            inputs[i] = rubric is not null ? rubric[i] : null;
                        }
                    }
                    else { refs.Add(direct); checks.Add(ValidScore(direct,item.Maximum)); }
                    string earnFormula = $"IF(AND({string.Join(",",checks)}),IF(COUNT({string.Join(",",refs)})={refs.Count},SUM({string.Join(",",refs)}),\"\"),NA())";
                    object? daysFormula = null, deductionFormula = null;
                    string netFormula = $"IF({earned}=\"\",\"\",{earned})";
                    if (rule.LateSubmission.IsEnabled && item.Deadline.HasValue)
                    {
                        string due = item.Deadline.Value.ToOffset(TimeSpan.FromHours(8)).DateTime.ToOADate().ToString("R",CultureInfo.InvariantCulture);
                        daysFormula = new Formula($"IF({submitted}=\"\",\"\",IF(ISNUMBER({submitted}),IF({submitted}<1,NA(),IF({submitted}<={due},0,MAX(1,INT({submitted})-INT({due})))),NA()))");
                        var rates = "0," + string.Join(",",rule.LateSubmission.Days.Select(d => N(d.DeductionPercent)));
                        int count = rule.LateSubmission.Days.Count;
                        deductionFormula = new Formula($"IF({late}=\"\",\"\",IF({late}>{count},{N(item.Maximum)},ROUND({N(item.Maximum)}*CHOOSE({late}+1,{rates})/100,2)))");
                        netFormula = $"IF(ISERROR({earned}),NA(),IF({late}=\"\",\"\",IF({late}>{count},0,IF({earned}=\"\",\"\",MAX(0,{earned}-{deduction})))))";
                    }
                    scoreRows.Add(Row(new object?[] {student.StudentNo,student.StudentName,item.ComponentName,
                        item.Label + (string.IsNullOrWhiteSpace(item.ActivityTitle) ? "" : " — " + item.ActivityTitle),
                        item.Maximum, rule.EntryMode == AssessmentEntryMode.Direct ? saved?.DirectScore : null,
                        PH(saved is null ? null : AssessmentScoreRecordRules.AsUtcOffset(saved.SubmittedAtUtc))}
                        .Concat(inputs).Concat(new object?[] {new Formula(earnFormula),daysFormula,deductionFormula,
                            new Formula(netFormula), item.Open ? "Open at export" : "Closed at export (offline reference)",item.ItemId}).ToArray()));
                    studentSlots.Add(new(item, "'Score entry'!" + C(netCol,row)));
                }
            }
            var scores = new Sheet("Score entry",scoreRows);

            var header = new object?[] {"Student no","Student name","Section"}
                .Concat(rules.Select(r => (object?)$"{Name(r.ComponentType)} (%) — {r.WeightPercent:0.##}%"))
                .Concat(new object?[] {"Running grade (%)","Equivalent","Remarks","Assessed weight (%)"}).ToArray();
            var recorded = new Sheet("Recorded grades", new() { header });
            var offline = new Sheet("Offline gradebook", new() { header });
            var helpers = new Sheet("Calculation ratios", new() { Row(new object?[] {"Student no","Student name","Section"}
                .Concat(rules.Select(r=>(object?)Name(r.ComponentType))).ToArray()) });
            foreach (var student in p.Roster)
            {
                var g = gradeByStudent[student.EnrollmentId];
                var components = g.Grade?.Components;
                decimal? weight = components?.Where(c => c.Percentage.HasValue).Sum(c => c.WeightPercent);
                object?[] start = {student.StudentNo,student.StudentName,student.Section};
                recorded.Rows.Add(Row(start.Concat(rules.Select(r => (object?)components?.FirstOrDefault(c => c.ComponentType == r.ComponentType)?.Percentage))
                    .Concat(new object?[] {g.Grade?.OverallPercent,g.Grade?.GradeEquivalent,g.Grade?.IsPassing switch {true=>"Passing",false=>"At risk / failing",_=>g.Status},weight}).ToArray()));

                if (g.Grade is null || config is null)
                {
                    offline.Rows.Add(Row(start.Concat(new object?[rules.Count]).Concat(new object?[] {null,null,"REVIEW: "+g.Status,null}).ToArray()));
                    helpers.Rows.Add(Row(start.Concat(new object?[rules.Count]).ToArray()));
                    continue;
                }
                int row = offline.Rows.Count+1;
                var calculated = new List<object?>(); var helperValues = new List<object?>();
                var compRefs = new List<string>();
                var total = new List<string>(); var represented = new List<string>();
                for (int i=0;i<rules.Count;i++)
                {
                    var rule = rules[i]; string compRef=C(i+4,row);
                    var selected = slots[student.EnrollmentId].Where(s=>s.Item.Type==rule.ComponentType).ToList();
                    if (selected.Count==0 || rule.ComponentType==ComponentType.Attendance) { calculated.Add(null); helperValues.Add(null); }
                    else
                    {
                        helperValues.Add(new Formula(ComponentRatio(rule,selected)));
                        string ratio="'Calculation ratios'!"+compRef;
                        calculated.Add(new Formula($"IF(ISNUMBER({ratio}),({ratio})*{N(rule.Multiplier)}+{N(rule.Base)},IF(ISERROR({ratio}),NA(),\"\"))"));
                    }
                    compRefs.Add(compRef);
                    total.Add($"IF(ISNUMBER({compRef}),{compRef}*{N(rule.WeightPercent)},0)");
                    represented.Add(Present(compRef,rule.WeightPercent));
                }
                string running=C(4+rules.Count,row);
                string invalid=Or(compRefs.Select(c=>$"ISERROR({c})"));
                string den=Add(represented);
                string overall=$"IF({invalid},NA(),{Ratio(Add(total),den)})";
                string scale=Q("Scale unavailable"),pass=Q("Scale unavailable");
                foreach (var s in config.GradeScale.OrderBy(s=>s.MinimumPercent))
                {
                    scale=$"IF({running}>={N(s.MinimumPercent)},{Q(s.Equivalent)},{scale})";
                    pass=$"IF({running}>={N(s.MinimumPercent)},{Q(s.IsPassing?"Passing":"At risk / failing")},{pass})";
                }
                helpers.Rows.Add(Row(start.Concat(helperValues).ToArray()));
                offline.Rows.Add(Row(start.Concat(calculated).Concat(new object?[]{
                    new Formula(overall),new Formula($"IF({running}=\"\",\"\",{scale})"),
                    new Formula($"IF({running}=\"\",\"Awaiting grade\",{pass})"),new Formula($"IF({invalid},NA(),{den})")}).ToArray()));
            }

            var setup = new Sheet("Assessment setup",new() {
                Row("Item ID","Component","Assessment","Activity title","Status","Maximum","Period","Quiz kind","Approved weight","Multiplier","Base","Calculation method","Deadline (PH)","Late deductions (%)")
            });
            var rubrics = new Sheet("Rubrics",new(){Row("Item ID","Assessment","Criterion number","Criterion name","Maximum")});
            foreach (var item in p.Items)
            {
                var r=item.Rule;
                setup.Rows.Add(Row(item.ItemId,item.ComponentName,item.Label,item.ActivityTitle,item.Status,item.Eligible?item.Maximum:null,
                    item.Period.ToString(),item.Kind.ToString(),r?.WeightPercent,r?.Multiplier,r?.Base,r?.CalculationMode.ToString(),PH(item.Deadline),
                    r?.LateSubmission.IsEnabled==true?string.Join(" / ",r.LateSubmission.Days.Select(d=>N(d.DeductionPercent))):null));
                if(r?.EntryMode==AssessmentEntryMode.Rubric)
                    for(int k=0;k<r.RubricCriteria.Count;k++)
                        rubrics.Rows.Add(Row(item.ItemId,item.Label,k+1,r.RubricCriteria[k].Name,r.RubricCriteria[k].MaximumPoints));
            }
            var scaleSheet=new Sheet("Approved scale",new(){Row("Minimum %","Grade equivalent","Passing")});
            if(config is not null)
                foreach(var s in config.GradeScale.OrderByDescending(s=>s.MinimumPercent))
                    scaleSheet.Rows.Add(Row(s.MinimumPercent,s.Equivalent,s.IsPassing?"Yes":"No"));
            var report=new Sheet("Grade report",new(){Row("PROVISIONAL — review before submission","Not an official final grade"),
                Row("Student no","Student name","Section","Running grade (%)","Equivalent","Remarks","Assessed weight (%)")});
            for(int i=0;i<p.Roster.Count;i++)
            {
                var student=p.Roster[i];int sourceRow=i+2;
                object Link(int c) { string r="'Offline gradebook'!"+C(c,sourceRow); return new Formula($"IF({r}=\"\",\"\",{r})"); }
                report.Rows.Add(Row(student.StudentNo,student.StudentName,student.Section,Link(4+rules.Count),
                    Link(5+rules.Count),Link(6+rules.Count),Link(7+rules.Count)));
            }
            var sheets=new List<Sheet>{readme,recorded,offline,report,scores,setup,rubrics,scaleSheet,helpers};
            sheets.Add(TableSheet("Attendance meetings",p.Tables["AttendanceMeetings"]));
            sheets.Add(TableSheet("Attendance records",p.Tables["AttendanceRecords"],p.Roster));
            sheets.Add(TableSheet("Participation history",p.Tables["ParticipationOpportunityEvents"],p.Roster));
            sheets.Add(TableSheet("Score corrections",p.Tables["AssessmentScoreCorrections"]));
            sheets.Add(TableSheet("Attendance corrections",p.Tables["AttendanceCorrectionHistories"]));
            sheets.Add(TableSheet("Grading revision history",p.Tables["GradingConfigurationRevisions"]));
            sheets.Add(TableSheet("Attendance policy",p.Tables["AttendancePolicies"]));
            sheets.Add(TableSheet("Attendance policy changes",p.Tables["ClassAttendancePolicyChanges"]));
            return Write(sheets);
        }

        // Preserve readable evidence even if an exceptionally large/complex
        // workbook cannot generate every offline formula.
        public static byte[] BuildSnapshotOnly(BackupPayload p)
        {
            var roster = p.Roster;
            var types = p.Items.GroupBy(i => i.Type).ToDictionary(g => g.Key, g => g.First().ComponentName);
            var components = p.Grades.Where(g => g.Grade is not null).SelectMany(g => g.Grade!.Components)
                .GroupBy(c => c.ComponentType).Select(g => g.First()).ToList();
            var grades = p.Grades.ToDictionary(g => g.EnrollmentId);
            var sheet = new Sheet("Recorded grades",new() { Row(new object?[] {"Student no","Student name","Section"}
                .Concat(components.Select(c=>(object?)types.GetValueOrDefault(c.ComponentType,c.ComponentType.ToString())))
                .Concat(new object?[]{"Running grade (%)","Equivalent","Remarks"}).ToArray()) });
            foreach(var student in roster)
            {
                var g=grades[student.EnrollmentId];
                sheet.Rows.Add(Row(new object?[]{student.StudentNo,student.StudentName,student.Section}
                    .Concat(components.Select(c=>(object?)g.Grade?.Components.FirstOrDefault(x=>x.ComponentType==c.ComponentType)?.Percentage))
                    .Concat(new object?[]{g.Grade?.OverallPercent,g.Grade?.GradeEquivalent,g.Status}).ToArray()));
            }
            return Write(new List<Sheet>{new("Instructions",new(){Row("CONFIDENTIAL — verified snapshot only"),
                Row("Offline formulas were unavailable for this export. The recovery file contains class evidence."),
                Row(p.Class.SubjectCode,p.Class.SubjectTitle,p.Class.Section,p.Class.Term,p.Class.SchoolYear)}),sheet,
                TableSheet("Assessment records",p.Tables["AssessmentScoreRecords"],roster),
                TableSheet("Attendance records",p.Tables["AttendanceRecords"],roster),
                TableSheet("Participation history",p.Tables["ParticipationOpportunityEvents"],roster)});
        }

        private static string ComponentRatio(ComponentGradingRule rule,List<Slot> slots)
        {
            string Calculate(List<Slot> items)
            {
                if(items.Count==0)return Q("");
                return Ratio(Add(items.Select(s=>NumOrZero(s.Ref))),Add(items.Select(s=>Present(s.Ref,s.Item.Maximum))));
            }
            string ratio;
            if(rule.CalculationMode==GradeCalculationMode.WeightedExamPeriods)
            {
                var periods=new[]{(AssessmentPeriod.Prelim,rule.PrelimWeightPercent),(AssessmentPeriod.Midterm,rule.MidtermWeightPercent),(AssessmentPeriod.Finals,rule.FinalsWeightPercent)};
                var ratios=periods.Where(p=>p.Item2>0).Select(p=>(Expr:Calculate(slots.Where(s=>s.Item.Period==p.Item1).ToList()),Weight:p.Item2)).ToList();
                ratio=Ratio(Add(ratios.Select(r=>$"IF(ISNUMBER({r.Expr}),({r.Expr})*{N(r.Weight)},0)")),Add(ratios.Select(r=>Present(r.Expr,r.Weight))));
            }
            else if(rule.CalculationMode==GradeCalculationMode.QuizReplacement)
            {
                var amounts=new List<string>();var maxes=new List<string>();
                foreach(var period in new[]{AssessmentPeriod.Prelim,AssessmentPeriod.Midterm,AssessmentPeriod.Finals})
                {
                    var sh=slots.SingleOrDefault(s=>s.Item.Period==period&&s.Item.Kind==QuizKind.Short);
                    var lo=slots.SingleOrDefault(s=>s.Item.Period==period&&s.Item.Kind==QuizKind.Long);
                    var co=slots.SingleOrDefault(s=>s.Item.Period==period&&s.Item.Kind==QuizKind.Consideration);
                    string s=sh?.Ref??Q(""),l=lo?.Ref??Q(""),c=co?.Ref??Q("");
                    decimal sm=sh?.Item.Maximum??1m,lm=lo?.Item.Maximum??1m,cm=co?.Item.Maximum??1m;
                    string sn=NumOrZero(s),ln=NumOrZero(l),cn=NumOrZero(c);
                    string sr=$"({sn}/{N(sm)})",lr=$"({ln}/{N(lm)})",cr=$"({cn}/{N(cm)})";
                    string rs=$"MAX(0,{cr}-{sr})*{N(sm)}",rl=$"MAX(0,{cr}-{lr})*{N(lm)}";
                    string delta=$"IF(ISNUMBER({c}),IF(ISNUMBER({s}),IF(ISNUMBER({l}),IF({sr}<={lr},{rs},{rl}),{rs}),IF(ISNUMBER({l}),{rl},{cn})),0)";
                    amounts.Add($"({sn}+{ln}+{delta})");
                    maxes.Add($"({Present(s,sm)}+{Present(l,lm)}+IF(OR(ISNUMBER({s}),ISNUMBER({l})),0,{Present(c,cm)}))");
                }
                ratio=Ratio(Add(amounts),Add(maxes));
            }
            else ratio=Calculate(slots);
            return $"IF({Or(slots.Select(s=>$"ISERROR({s.Ref})"))},NA(),{ratio})";
        }

        private static Sheet TableSheet(string name,JsonElement values,IReadOnlyList<BackupStudent>? roster=null)
        {
            var records=values.EnumerateArray().ToList();
            var columns=records.SelectMany(e=>e.EnumerateObject().Select(p=>p.Name)).Distinct().ToList();
            var sheet=new Sheet(name,new(){columns.Count==0?Row("No records"):Row((roster is null?Array.Empty<object?>():new object?[]{"Student no","Student name"}).Concat(columns.Cast<object?>()).ToArray())});
            var students=roster?.ToDictionary(s=>s.EnrollmentId);
            foreach(var entry in records)
            {
                var result=new List<object?>();
                if(students is not null)
                {
                    var student=entry.TryGetProperty("EnrollmentId",out var id)&&id.TryGetInt32(out int n)?students.GetValueOrDefault(n):null;
                    result.Add(student?.StudentNo);result.Add(student?.StudentName);
                }
                foreach(var col in columns)
                {
                    if(!entry.TryGetProperty(col,out var v)||v.ValueKind==JsonValueKind.Null)result.Add(null);
                    else if(v.ValueKind==JsonValueKind.Number&&v.TryGetDecimal(out var d))
                    {
                        if(name=="Attendance meetings"&&col=="Status") result.Add(((AttendanceMeetingStatus)(int)d).ToString());
                        else if((name=="Attendance records"&&col=="Status")||(name=="Attendance corrections"&&(col=="PreviousStatus"||col=="NewStatus")))
                            result.Add(AttendanceMonitoringRules.StatusLabel((AttendanceStatus)(int)d));
                        else if(name=="Participation history"&&col=="Method")result.Add(ParticipationMonitoringRules.MethodLabel((ParticipationMethod)(int)d));
                        else if(name=="Participation history"&&col=="Outcome")result.Add(ParticipationMonitoringRules.OutcomeLabel((ParticipationOutcome)(int)d));
                        else result.Add(d);
                    }
                    else result.Add(v.ValueKind==JsonValueKind.String?v.GetString():v.GetRawText());
                }
                sheet.Rows.Add(result.ToArray());
            }
            return sheet;
        }

        private static byte[] Write(List<Sheet> sheets)
        {
            using var output=new MemoryStream();
            using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
            {
                void Xml(string path,Action<XmlWriter> action)
                {
                    using var raw=zip.CreateEntry(path).Open();
                    using var x=XmlWriter.Create(raw,new XmlWriterSettings{Encoding=new UTF8Encoding(false)});
                    x.WriteStartDocument();action(x);x.WriteEndDocument();
                }
                void Element(XmlWriter x,string ns,string label,params (string Key,string Value)[] attrs)
                {
                    x.WriteStartElement(label,ns);foreach(var a in attrs)x.WriteAttributeString(a.Key,a.Value);x.WriteEndElement();
                }
                string types="http://schemas.openxmlformats.org/package/2006/content-types";
                Xml("[Content_Types].xml",x=>{
                    x.WriteStartElement("Types",types);
                    Element(x,types,"Default",("Extension","rels"),("ContentType","application/vnd.openxmlformats-package.relationships+xml"));
                    Element(x,types,"Default",("Extension","xml"),("ContentType","application/xml"));
                    Element(x,types,"Override",("PartName","/xl/workbook.xml"),("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"));
                    Element(x,types,"Override",("PartName","/xl/styles.xml"),("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"));
                    for(int i=1;i<=sheets.Count;i++)Element(x,types,"Override",("PartName",$"/xl/worksheets/sheet{i}.xml"),("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"));
                    x.WriteEndElement();});
                Xml("_rels/.rels",x=>{x.WriteStartElement("Relationships",Rels);Element(x,Rels,"Relationship",("Id","rId1"),("Type",OfficeRels+"/officeDocument"),("Target","xl/workbook.xml"));x.WriteEndElement();});
                Xml("xl/workbook.xml",x=>{
                    x.WriteStartElement("workbook",Ns);x.WriteStartElement("sheets",Ns);
                    for(int i=1;i<=sheets.Count;i++){x.WriteStartElement("sheet",Ns);x.WriteAttributeString("name",sheets[i-1].Name);x.WriteAttributeString("sheetId",i.ToString());x.WriteAttributeString("r","id",OfficeRels,"rId"+i);x.WriteEndElement();}
                    x.WriteEndElement();Element(x,Ns,"calcPr",("calcMode","auto"),("fullCalcOnLoad","1"),("forceFullCalc","1"));x.WriteEndElement();});
                Xml("xl/_rels/workbook.xml.rels",x=>{
                    x.WriteStartElement("Relationships",Rels);
                    for(int i=1;i<=sheets.Count;i++)Element(x,Rels,"Relationship",("Id","rId"+i),("Type",OfficeRels+"/worksheet"),("Target",$"worksheets/sheet{i}.xml"));
                    Element(x,Rels,"Relationship",("Id","rId"+(sheets.Count+1)),("Type",OfficeRels+"/styles"),("Target","styles.xml"));x.WriteEndElement();});
                using(var writer=new StreamWriter(zip.CreateEntry("xl/styles.xml").Open(),new UTF8Encoding(false)))
                    writer.Write("""
                    <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="1"><numFmt numFmtId="164" formatCode="yyyy-mm-dd hh:mm:ss"/></numFmts><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><color rgb="FFFFFFFF"/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF20466F"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="4"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="2" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>
                    """);
                for(int i=0;i<sheets.Count;i++)
                {
                    var sheet=sheets[i];
                    Xml($"xl/worksheets/sheet{i+1}.xml",x=>{
                        x.WriteStartElement("worksheet",Ns);
                        x.WriteStartElement("sheetViews",Ns);x.WriteStartElement("sheetView",Ns);x.WriteAttributeString("workbookViewId","0");
                        Element(x,Ns,"pane",("ySplit","1"),("topLeftCell","A2"),("activePane","bottomLeft"),("state","frozen"));
                        x.WriteEndElement();x.WriteEndElement();
                        x.WriteStartElement("cols",Ns);
                        Element(x,Ns,"col",("min","1"),("max","1"),("width",sheet.Name=="Instructions"?"110":"22"),("customWidth","1"));
                        Element(x,Ns,"col",("min","2"),("max","2"),("width","30"),("customWidth","1"));
                        Element(x,Ns,"col",("min","3"),("max",Math.Max(3,sheet.Rows.Max(r=>r.Length)).ToString()),("width","20"),("customWidth","1"));
                        x.WriteEndElement();
                        x.WriteStartElement("sheetData",Ns);
                        for(int r=0;r<sheet.Rows.Count;r++){
                            var row=sheet.Rows[r];x.WriteStartElement("row",Ns);x.WriteAttributeString("r",(r+1).ToString());
                            for(int c=0;c<row.Length;c++){
                                var v=row[c];if(v is null)continue;
                                x.WriteStartElement("c",Ns);x.WriteAttributeString("r",C(c+1,r+1));
                                if(v is Formula f){
                                    if(f.Text.Length>8192)throw new InvalidOperationException("A formula exceeds Excel's length limit. Export the existing Overall Grades report instead.");
                                    x.WriteAttributeString("s","3");x.WriteElementString("f",Ns,f.Text);
                                }else if(v is DateCell dt){
                                    x.WriteAttributeString("s","1");x.WriteElementString("v",Ns,dt.Value.ToOADate().ToString("R",CultureInfo.InvariantCulture));
                                }else if(v is decimal||v is int||v is long){
                                    if(r==0)x.WriteAttributeString("s","2");
                                    x.WriteElementString("v",Ns,Convert.ToString(v,CultureInfo.InvariantCulture));
                                }else{
                                    if(r==0)x.WriteAttributeString("s","2");
                                    x.WriteAttributeString("t","inlineStr");x.WriteStartElement("is",Ns);x.WriteStartElement("t",Ns);
                                    x.WriteAttributeString("xml","space","http://www.w3.org/XML/1998/namespace","preserve");
                                    var s=Convert.ToString(v,CultureInfo.InvariantCulture)??"";
                                    if(s.Length>32000)s=s.Substring(0,32000)+" [truncated; see snapshot]";
                                    x.WriteString(string.Concat(s.Where(ch=>!char.IsControl(ch)||ch is '\t' or '\r' or '\n')));
                                    x.WriteEndElement();x.WriteEndElement();
                                }
                                x.WriteEndElement();
                            }
                            x.WriteEndElement();
                        }
                        x.WriteEndElement();x.WriteEndElement();});
                }
            }
            return output.ToArray();
        }
    }
}
