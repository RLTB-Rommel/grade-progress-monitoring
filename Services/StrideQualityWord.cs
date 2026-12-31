using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace GradeProgressMonitoring.Services;

public enum QualityReportKind { FullPackage, Curriculum, CourseSpecifications, Syllabi, Faculty, ObeCqi, Resources, SourceSpecifications }

public static class StrideQualityWord
{
    private static readonly XNamespace R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace W="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static string Clean(string? s)
    {
        var value=s??"";
        var result=new System.Text.StringBuilder(value.Length);
        for(int i=0;i<value.Length;i++)
        {
            if(XmlConvert.IsXmlChar(value[i]))result.Append(value[i]);
            else if(char.IsHighSurrogate(value[i])&&i+1<value.Length&&char.IsLowSurrogate(value[i+1]))
                result.Append(value[i]).Append(value[++i]);
        }
        return result.ToString();
    }
    private static XElement E(string n,params object[] content)=>new(W+n,content);
    private static XAttribute A(string n,string value)=>new(W+n,value);
    private static XElement P(string? value,string style="Normal")
    {
        var p=E("p",E("pPr",E("pStyle",A("val",style))));
        var lines=Clean(value).Replace("\r","").Split('\n');
        for(int i=0;i<lines.Length;i++)
        {
            if(i>0)p.Add(E("r",E("br")));
            p.Add(E("r",E("t",new XAttribute(XNamespace.Xml+"space","preserve"),lines[i])));
        }
        return p;
    }
    private static XElement Table(IEnumerable<string[]> rows)
    {
        var t=E("tbl",E("tblPr",E("tblW",A("w","5000"),A("type","pct")),
            E("tblBorders",new[]{"top","left","bottom","right","insideH","insideV"}.Select(n=>E(n,A("val","single"),A("sz","4"),A("color","CED8E3"))))));
        var data=rows.ToList();
        int columns=data.Count==0?1:Math.Max(1,data[0].Length);
        t.Add(E("tblGrid",Enumerable.Range(0,columns).Select(_=>E("gridCol",A("w",(10106/columns).ToString())))));
        bool first=true;
        foreach(var row in data)
        {
            var tr=E("tr");
            if(first)tr.Add(E("trPr",E("tblHeader")));
            foreach(var cell in row)
            {
                var tc=E("tc");
                if(first)tc.Add(E("tcPr",E("shd",A("fill","DFE9F4"))));
                tc.Add(P(cell,first?"TableHeader":"TableBody"));tr.Add(tc);
            }
            t.Add(tr);first=false;
        }
        return t;
    }
    private static string M(string? s)=>QualityRules.Missing(s);
    private static void Heading(XElement body,string title,string? text=null)
    {
        body.Add(P(title,"Heading1"));
        if(text!=null)body.Add(P(M(text)));
    }
    private static string Result(QualityResult? r)=>r is null?"[NEEDS INPUT: capture evidence]":
        $"{r.Label}\nRaw-score threshold: {r.ScoreThreshold}% | Target: {r.Target}%\nScored: {r.Scored}/{r.Enrolled} enrollment records | Attained: {r.Attained} | Invalid: {r.Invalid}\nObserved attainment among scored: {(r.Rate.HasValue?r.Rate.Value.ToString("0.##")+"%":"Not available")}\n{r.Interpretation}\nCaptured (UTC): {r.CapturedUtc}";
    public static string Label(QualityReportKind kind) => kind switch
    {
        QualityReportKind.FullPackage=>"Complete Academic Program Package",
        QualityReportKind.Curriculum=>"Curriculum and Curriculum Map",
        QualityReportKind.CourseSpecifications=>"Course Specifications",
        QualityReportKind.Syllabi=>"Course Syllabi",
        QualityReportKind.Faculty=>"Faculty Profile and Teaching Assignments",
        QualityReportKind.ObeCqi=>"Outcomes Assessment and Continuous Quality Improvement",
        QualityReportKind.Resources=>"Library and Laboratory Resources",
        QualityReportKind.SourceSpecifications=>"Unverified Source Specification Library",
        _=>throw new ArgumentOutOfRangeException(nameof(kind))
    };
    public static byte[] Generate(QualityCurriculum c, QualityPackage p,int revision,bool reviewed,string savedUtc,
        QualityReportKind kind=QualityReportKind.FullPackage,string? courseKey=null)
    {
        if(!Enum.IsDefined(typeof(QualityReportKind),kind))throw new InvalidOperationException("Invalid report selection.");
        bool individual=kind is QualityReportKind.CourseSpecifications or QualityReportKind.Syllabi;
        var selectedCourses=individual&&!string.IsNullOrWhiteSpace(courseKey)?p.Courses.Where(x=>x.Key==courseKey).ToList():p.Courses;
        if(individual&&!string.IsNullOrWhiteSpace(courseKey)&&selectedCourses.Count!=1)
            throw new InvalidOperationException("The selected course is not present in this saved revision.");
        if(kind==QualityReportKind.SourceSpecifications&&p.ReferenceSpecifications.Count==0)
            throw new InvalidOperationException("This saved revision does not contain a separate source specification library.");

        var body=E("body");
        body.Add(P("STRIDE","Title"),P("ACADEMIC PROGRAM PACKAGE","Subtitle"),P(M(p.SnapshotProgram),"Title"),
            P($"{M(p.SnapshotDepartment)} | {M(p.SnapshotCurriculum)} | {M(p.SnapshotYear)}"),
            P($"Revision {revision} • {(reviewed?"Reviewed internal baseline":"WORKING DRAFT — FOR ACADEMIC REVIEW")} • Saved (UTC): {savedUtc}"),
            P("This document is a structured STRIDE report, not an official regulatory template or certification. Verify source references, approvals, annexes and regulatory requirements before submission."),
            P("Source: "+M(p.Source)));
        if(reviewed) { body.Add(P("Recorded readiness issues at review: "+p.ReviewedGaps.Count)); foreach(var gap in p.ReviewedGaps)body.Add(P("• "+gap)); }
        Heading(body,"1. Name of Program",p.SnapshotProgram);
        Heading(body,"2. Nature of the Field of Study",p.FieldOfStudy);
        Heading(body,"3. Program Educational Objectives",p.Objectives);
        Heading(body,"4. Professional Careers / Occupations",p.Careers);
        Heading(body,"5. Allied Programs",p.AlliedPrograms);
        Heading(body,"6. Institutional and Program Outcomes",p.InstitutionalOutcomes);
        body.Add(Table(new[]{new[]{"Outcome code","Program outcome"}}.Concat(p.Outcomes.Select(o=>new[]{o.Code,M(o.Text)}))));
        Heading(body,"7. Performance Indicators and Criteria");
        body.Add(Table(new[]{new[]{"Indicator","Criterion","Key courses","Assessment methods","Approved standard"}}.Concat(p.Indicators.Select(i=>new[]{M(i.Code),M(i.Criterion),M(i.Courses),M(i.Methods),M(i.Standard)}))));
        Heading(body,"8. Program Assessment and Evaluation",p.AssessmentFramework);
        Heading(body,"9. Continuous Quality Improvement",p.CqiFramework);
        body.Add(P("Evidence below is item-level raw-score attainment; it is not automatically a program-outcome certification. Missing scores are not treated as failures or successes."));
        foreach(var q in p.Cqi)
        {
            body.Add(P(QualityRules.CourseName(p,q.CourseKey)+" — "+M(q.Outcome),"Heading2"),
                P("Baseline: "+Result(q.Before)),P("Cause: "+M(q.Cause)),P("Intervention: "+M(q.Action)),P("Responsible: "+M(q.Owner)+" | Due: "+M(q.Due)),
                P("Follow-up: "+Result(q.After)),P("Review and comparability: "+M(q.FollowUp)));
        }
        if(p.Cqi.Count==0)body.Add(P("[NEEDS INPUT: verified assessment evidence and CQI action records]"));
        Heading(body,"10. Curriculum Description",p.Description);
        Heading(body,"11. Curriculum and Program of Study");
        body.Add(Table(new[]{new[]{"Code","Course","Category","Year / term","Units","Contact hours","Prerequisites"}}.Concat(p.Courses.Select(x=>new[]{M(x.Code),M(x.Title),M(x.Category),M(x.Year)+" / "+M(x.Term),M(x.Units),M(x.LectureLabHours),M(x.Prerequisites)}))));
        Heading(body,"12. Curriculum Map");
        body.Add(P("I — Introductory; E — Enabling; D — Demonstrating. A blank mapping is not a verified alignment."));
        // One row per link keeps the Word report legible even with many outcomes.
        body.Add(Table(new[]{new[]{"Course","Outcome","Mapping"}}.Concat(p.Courses.SelectMany(x=>x.Mapping.Count==0?new[]{new[]{x.Code+" "+x.Title,"[NEEDS INPUT]","[NEEDS INPUT]"}}:x.Mapping.OrderBy(m=>m.Key).Select(m=>new[]{x.Code+" "+x.Title,m.Key,m.Value})))));
        Heading(body,"13. Outcomes-Based Teaching and Learning",p.Obtl);
        Heading(body,"14. Course Syllabus and Course Specifications","See Annex III and Annex V below. Each generated syllabus requires academic review.");
        Heading(body,"15. Faculty Profile",p.FacultyNotes);
        body.Add(P("Class assignments captured from curriculum-linked offerings, not a verified faculty qualifications list. School years: "+M(p.AssignmentSchoolYears)+" | Captured (UTC): "+M(p.AssignmentCapturedUtc)));
        body.Add(Table(new[]{new[]{"Faculty","Reporting position","Subject","Term","School year"}}.Concat(p.AssignmentSnapshot.Select(a=>new[]{a.Name,M(a.Position),a.Code+" "+a.Subject,a.Term,a.Year}))));
        Heading(body,"16. Library and Other Learning Resources",p.LibraryNotes);
        body.Add(Table(new[]{new[]{"Resource","Course","Bibliographic reference","Verification"}}.Concat(p.Resources.Where(r=>r.Kind=="Library").Select(r=>new[]{M(r.Name),QualityRules.CourseName(p,r.CourseKey),M(r.Reference),M(r.Verification)}))));
        Heading(body,"17. Laboratory Equipment and Resources",p.LaboratoryNotes);
        body.Add(Table(new[]{new[]{"Resource","Course","Required","Available","Shortfall","Evidence"}}.Concat(p.Resources.Where(r=>r.Kind=="Laboratory").Select(r=>new[]{M(r.Name),QualityRules.CourseName(p,r.CourseKey),r.Required?.ToString()??"[NEEDS INPUT]",r.Available?.ToString()??"[NEEDS INPUT]",r.Gap?.ToString()??"Not assessed",M(r.Reference)+"\n"+M(r.Verification)}))));
        Heading(body,"Annex I — Competency Standards",p.CompetencyStandards);
        Heading(body,"Annex II — Curriculum","See sections 11 and 12. Verify program-of-study totals, prerequisites and approved mapping against the official curriculum.");
        Heading(body,"Annex III — Course Specifications");
        if(p.ReferenceSpecifications.Count>0)body.Add(P($"Workspace retains {p.ReferenceSpecifications.Count} original source specifications as references. This export contains the curriculum course fields currently recorded; verify applicability and attach original specifications as needed."));
        if(selectedCourses.Count==0)body.Add(P("[NEEDS INPUT: verified curriculum courses and specifications]"));
        foreach(var x in selectedCourses)
        {
            body.Add(P(M(x.Code)+" — "+x.Title,"Heading2"));
            body.Add(Table(new[]{new[]{"Field","Specification"},
                new[]{"Specification source / review note",M(x.SpecificationReference)},new[]{"Course description",M(x.Description)},new[]{"Units / contact hours",M(x.Units)+" / "+M(x.LectureLabHours)},new[]{"Prerequisites / co-requisites",M(x.Prerequisites)},new[]{"Course outcomes",M(x.CourseOutcomes)},
                new[]{"Source program outcome links (unverified)",M(x.SourceOutcomeLinks)},new[]{"Recorded curriculum mapping",x.Mapping.Count==0?"[NEEDS INPUT]":string.Join(", ",x.Mapping.Select(m=>m.Key+": "+m.Value))},
                new[]{"Course outline",M(x.Outline)},new[]{"Faculty competency requirements",M(x.FacultyCompetencies)}}));
        }
        Heading(body,"Annex IV — Laboratory Requirements","See section 17. Attach and verify official laboratory specifications; unrecorded quantities are unknown.");
        Heading(body,"Annex V — Course Syllabi");
        if(selectedCourses.Count==0)body.Add(P("[NEEDS INPUT: verified curriculum courses and specifications]"));
        foreach(var x in selectedCourses)
        {
            body.Add(P(M(x.Code)+" — "+x.Title,"Heading2"));
            body.Add(Table(new[]{new[]{"Field","Syllabus"},new[]{"Credit units / contact hours",M(x.Units)+" / "+M(x.LectureLabHours)},new[]{"Prerequisites",M(x.Prerequisites)},new[]{"Description",M(x.Description)},new[]{"Course outcomes",M(x.CourseOutcomes)},
                new[]{"Program outcome mapping",x.Mapping.Count==0?"[NEEDS INPUT]":string.Join(", ",x.Mapping.Select(m=>m.Key+": "+m.Value))},new[]{"Course outline",M(x.Outline)},new[]{"Teaching and learning activities",M(x.Activities)},new[]{"Assessment tasks",M(x.Assessment)},new[]{"Final grade evaluation",M(x.Grading)},new[]{"Learning resources",M(x.References)},new[]{"Policies",M(x.Policies)},new[]{"Revision information",M(x.RevisionNote)}}));
        }
        if(kind==QualityReportKind.SourceSpecifications)
        {
            Heading(body,"Annex III — Source Specification Library","These are source-document transcriptions, not verified or adopted syllabi. No curriculum mapping or grading configuration is inferred.");
            foreach(var spec in p.ReferenceSpecifications)
            {
                body.Add(P(spec.Title,"Heading2"),Table(new[]{new[]{"Field","Source reference"},
                    new[]{"Description",M(spec.Description)},new[]{"Units",M(spec.Units)},new[]{"Contact hours",M(spec.LectureLabHours)},
                    new[]{"Prerequisites / co-requisites",M(spec.Prerequisites)},new[]{"Course outcomes",M(spec.CourseOutcomes)},
                    new[]{"Source outcome links (unverified)",M(spec.SourceOutcomeLinks)},new[]{"Course outline",M(spec.Outline)}}));
            }
        }
        Heading(body,"Supporting Documents and Review",p.SupportingDocuments);
        body.Add(P("Review reference: "+M(p.ReviewReference)),P("Attach official COPC and any approved supporting evidence outside this draft export."));
        // Use the common source-document format: A4, one-inch margins, Times New Roman.
        // Wide matrices get landscape sections; no original document images or personnel data are embedded.
        var report=E("body");
        report.Add(P("TECHNOLOGICAL UNIVERSITY OF THE PHILIPPINES","CoverInstitution"),
            P(Label(kind).ToUpperInvariant(),"CoverTitle"),
            P(M(p.SnapshotProgram),"CoverProgram"),
            P(M(p.SnapshotDepartment),"CoverMeta"),
            P("Curriculum: "+M(p.SnapshotCurriculum)+"  |  Effective school year: "+M(p.SnapshotYear),"CoverMeta"));
        if(individual&&!string.IsNullOrWhiteSpace(courseKey))report.Add(P(selectedCourses[0].Code+" — "+selectedCourses[0].Title,"CoverMeta"));
        report.Add(P(reviewed?"REVIEWED INTERNAL BASELINE — VERIFY BEFORE SUBMISSION":"WORKING DRAFT — FOR ACADEMIC REVIEW","CoverStatus"),
            P($"Saved revision {revision} | Saved (UTC): {savedUtc}","CoverMeta"),
            P("Source: "+M(p.Source),"Note"),
            P("Generated by STRIDE from the saved revision. Verify all academic references, signatures, regulatory requirements and annexes before submission. This is not a compliance certification or an exact reproduction of the original institutional template.","Note"));
        report.Add(PageBreak(),P("TABLE OF CONTENTS","ContentsTitle"),Field(" TOC \\o \"1-2\" \\h \\z \\u ","Update the table of contents in Microsoft Word (Ctrl+A, F9)."));

        string? currentHeading=null;
        var groups=new List<(string Heading,List<XElement> Nodes)>();
        foreach(var node in body.Elements())
        {
            if(node.Name==W+"p" && (string?)node.Element(W+"pPr")?.Element(W+"pStyle")?.Attribute(W+"val")=="Heading1")
            {
                currentHeading=string.Concat(node.Descendants(W+"t").Select(t=>t.Value));
                groups.Add((currentHeading,new List<XElement>()));
            }
            if(currentHeading!=null)groups[^1].Nodes.Add(node);
        }
        bool landscape=false,firstSection=true;
        foreach(var group in groups.Where(g=>Include(kind,g.Heading)))
        {
            bool wide=Wide(group.Heading);
            if(wide!=landscape)
            {
                report.Add(E("p",E("pPr",SectionProperties(landscape,true))));
                landscape=wide;
            }
            else if(firstSection)report.Add(PageBreak());
            firstSection=false;
            foreach(var node in group.Nodes)
            {
                var copy=new XElement(node);
                if(copy.Name==W+"tbl")ResizeTable(copy,landscape);
                report.Add(copy);
            }
        }
        if(landscape){report.Add(E("p",E("pPr",SectionProperties(true,true))));landscape=false;}
        report.Add(P("Document review and authorization","Heading1"),
            P("Academic review reference: "+M(p.ReviewReference)),
            P("Prepared by: ____________________________     Date: ______________"),
            P("Reviewed by: ____________________________     Date: ______________"),
            P("Approved by (if required): ____________________________     Date: ______________"),
            P("Signatures and approval requirements must be completed by authorized university personnel; STRIDE does not apply electronic signatures.","Note"));
        if(reviewed)
        {
            report.Add(P("Recorded readiness issues at review: "+p.ReviewedGaps.Count,"Heading2"));
            foreach(var gap in p.ReviewedGaps)report.Add(P("• "+gap,"Note"));
        }
        report.Add(SectionProperties(landscape,false));
        var document=new XDocument(new XDeclaration("1.0","UTF-8","yes"),E("document",new XAttribute(XNamespace.Xmlns+"w",W),new XAttribute(XNamespace.Xmlns+"r",R),report));
        using var output=new MemoryStream();
        using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            Write(zip,"[Content_Types].xml","""
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/><Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/><Override PartName="/word/settings.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.settings+xml"/><Override PartName="/word/header1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.header+xml"/><Override PartName="/word/footer1.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.footer+xml"/></Types>
                """);
            Write(zip,"_rels/.rels","""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>
                """);
            Write(zip,"word/_rels/document.xml.rels","""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/settings" Target="settings.xml"/><Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/header" Target="header1.xml"/><Relationship Id="rId4" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/footer" Target="footer1.xml"/></Relationships>
                """);
            Write(zip,"word/document.xml",document.ToString(SaveOptions.DisableFormatting));
            Write(zip,"word/settings.xml","""
                <w:settings xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:updateFields w:val="true"/></w:settings>
                """);
            Write(zip,"word/header1.xml",E("hdr",new XAttribute(XNamespace.Xmlns+"w",W),P("STRIDE  |  "+M(p.SnapshotDepartment),"HeaderNote")).ToString(SaveOptions.DisableFormatting));
            var footer=P("STRIDE • Revision "+revision+"  |  Page ","FooterNote");
            foreach(var run in Field(" PAGE ","1").Elements(W+"r"))footer.Add(new XElement(run));
            Write(zip,"word/footer1.xml",E("ftr",new XAttribute(XNamespace.Xmlns+"w",W),footer).ToString(SaveOptions.DisableFormatting));
            Write(zip,"word/styles.xml","""
                <w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                <w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii="Times New Roman" w:hAnsi="Times New Roman" w:cs="Times New Roman"/><w:sz w:val="24"/><w:szCs w:val="24"/></w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:after="120" w:line="280" w:lineRule="auto"/></w:pPr></w:pPrDefault></w:docDefaults>
                <w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/><w:pPr><w:spacing w:after="120"/><w:jc w:val="both"/></w:pPr><w:rPr><w:sz w:val="24"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="CoverInstitution"><w:name w:val="Cover Institution"/><w:basedOn w:val="Normal"/><w:pPr><w:spacing w:before="560" w:after="500"/><w:jc w:val="center"/></w:pPr><w:rPr><w:b/><w:sz w:val="24"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="CoverTitle"><w:name w:val="Cover Title"/><w:basedOn w:val="Normal"/><w:pPr><w:spacing w:after="280"/><w:jc w:val="center"/></w:pPr><w:rPr><w:b/><w:sz w:val="44"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="CoverProgram"><w:name w:val="Cover Program"/><w:basedOn w:val="Normal"/><w:pPr><w:spacing w:after="500"/><w:jc w:val="center"/></w:pPr><w:rPr><w:b/><w:sz w:val="48"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="CoverMeta"><w:name w:val="Cover Metadata"/><w:basedOn w:val="Normal"/><w:pPr><w:jc w:val="center"/></w:pPr><w:rPr><w:sz w:val="24"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="CoverStatus"><w:name w:val="Cover Status"/><w:basedOn w:val="Normal"/><w:pPr><w:spacing w:before="300" w:after="200"/><w:jc w:val="center"/></w:pPr><w:rPr><w:b/><w:color w:val="804B16"/><w:sz w:val="22"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="ContentsTitle"><w:name w:val="Contents Title"/><w:basedOn w:val="Normal"/><w:pPr><w:spacing w:after="280"/><w:jc w:val="center"/></w:pPr><w:rPr><w:b/><w:sz w:val="36"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="Heading1"><w:name w:val="heading 1"/><w:basedOn w:val="Normal"/><w:pPr><w:keepNext/><w:spacing w:before="280" w:after="120"/><w:jc w:val="left"/><w:outlineLvl w:val="0"/></w:pPr><w:rPr><w:b/><w:sz w:val="28"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="Heading2"><w:name w:val="heading 2"/><w:basedOn w:val="Normal"/><w:pPr><w:keepNext/><w:spacing w:before="160" w:after="80"/><w:jc w:val="left"/><w:outlineLvl w:val="1"/></w:pPr><w:rPr><w:b/><w:sz w:val="24"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="Note"><w:name w:val="Report Note"/><w:basedOn w:val="Normal"/><w:pPr><w:jc w:val="left"/></w:pPr><w:rPr><w:color w:val="4C4C4C"/><w:sz w:val="20"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="HeaderNote"><w:name w:val="Report Header"/><w:basedOn w:val="Normal"/><w:pPr><w:jc w:val="left"/></w:pPr><w:rPr><w:color w:val="535353"/><w:sz w:val="18"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="FooterNote"><w:name w:val="Report Footer"/><w:basedOn w:val="Normal"/><w:pPr><w:jc w:val="right"/></w:pPr><w:rPr><w:color w:val="535353"/><w:sz w:val="18"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="TableHeader"><w:name w:val="Table Header"/><w:basedOn w:val="Normal"/><w:pPr><w:spacing w:after="60"/><w:jc w:val="left"/></w:pPr><w:rPr><w:b/><w:sz w:val="20"/></w:rPr></w:style>
                <w:style w:type="paragraph" w:styleId="TableBody"><w:name w:val="Table Body"/><w:basedOn w:val="Normal"/><w:pPr><w:spacing w:after="60" w:line="240" w:lineRule="auto"/><w:jc w:val="left"/></w:pPr><w:rPr><w:sz w:val="20"/></w:rPr></w:style>
                </w:styles>
                """);
        }
        return output.ToArray();
    }
    private static bool Include(QualityReportKind kind,string title)
    {
        if(title=="Supporting Documents and Review")return true;
        return kind switch
        {
            QualityReportKind.FullPackage=>title!="Annex III — Source Specification Library",
            QualityReportKind.Curriculum=>title.StartsWith("10.")||title.StartsWith("11.")||title.StartsWith("12.")||title.StartsWith("Annex II —"),
            QualityReportKind.CourseSpecifications=>title=="Annex III — Course Specifications",
            QualityReportKind.Syllabi=>title=="Annex V — Course Syllabi",
            QualityReportKind.Faculty=>title.StartsWith("15."),
            QualityReportKind.ObeCqi=>title.StartsWith("3.")||title.StartsWith("6.")||title.StartsWith("7.")||title.StartsWith("8.")||title.StartsWith("9."),
            QualityReportKind.Resources=>title.StartsWith("16.")||title.StartsWith("17.")||title.StartsWith("Annex IV —"),
            QualityReportKind.SourceSpecifications=>title=="Annex III — Source Specification Library",
            _=>false
        };
    }
    private static bool Wide(string title)=>title.StartsWith("7.")||title.StartsWith("11.")||title.StartsWith("12.")||
        title.StartsWith("15.")||title.StartsWith("16.")||title.StartsWith("17.");
    private static XElement PageBreak()=>E("p",E("r",E("br",A("type","page"))));
    private static XElement Field(string instruction,string placeholder)=>E("p",
        E("r",E("fldChar",A("fldCharType","begin"),A("dirty","true"))),
        E("r",E("instrText",new XAttribute(XNamespace.Xml+"space","preserve"),instruction)),
        E("r",E("fldChar",A("fldCharType","separate"))),E("r",E("t",placeholder)),
        E("r",E("fldChar",A("fldCharType","end"))));
    private static XElement SectionProperties(bool landscape,bool nextPage)
    {
        var section=E("sectPr",E("headerReference",A("type","default"),new XAttribute(R+"id","rId3")),
            E("footerReference",A("type","default"),new XAttribute(R+"id","rId4")));
        if(nextPage)section.Add(E("type",A("val","nextPage")));
        var page=E("pgSz",A("w",landscape?"16838":"11906"),A("h",landscape?"11906":"16838"));
        if(landscape)page.Add(A("orient","landscape"));
        section.Add(page,E("pgMar",A("top","1440"),A("right","1440"),A("bottom","1440"),A("left","1440"),
            A("header","720"),A("footer","720"),A("gutter","0")));
        return section;
    }
    private static void ResizeTable(XElement table,bool landscape)
    {
        int width=landscape?13958:9026;
        var grid=table.Element(W+"tblGrid");
        var columns=grid?.Elements(W+"gridCol").ToList()??new List<XElement>();
        if(columns.Count==0)return;
        double[] weights=columns.Count switch
        {
            2=>new[]{0.27,0.73},
            3=>new[]{0.49,0.33,0.18},
            4=>new[]{0.30,0.19,0.31,0.20},
            5=>new[]{0.18,0.28,0.22,0.16,0.16},
            6=>new[]{0.27,0.22,0.10,0.10,0.10,0.21},
            7=>new[]{0.10,0.25,0.15,0.13,0.08,0.13,0.16},
            _=>Enumerable.Repeat(1.0/columns.Count,columns.Count).ToArray()
        };
        var sum=weights.Sum();
        var sizes=weights.Select(w=>(int)Math.Round(width*w/sum)).ToArray();
        sizes[^1]+=width-sizes.Sum();
        for(int i=0;i<columns.Count;i++)columns[i].SetAttributeValue(W+"w",sizes[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach(var tr in table.Elements(W+"tr"))
        {
            int index=0;
            foreach(var tc in tr.Elements(W+"tc"))
            {
                if(index>=sizes.Length)break;
                var pr=tc.Element(W+"tcPr");
                if(pr==null){pr=E("tcPr");tc.AddFirst(pr);}
                pr.AddFirst(E("tcW",A("w",sizes[index++].ToString(System.Globalization.CultureInfo.InvariantCulture)),A("type","dxa")));
            }
        }
    }
    private static void Write(ZipArchive zip,string name,string text)
    {
        using var stream=zip.CreateEntry(name,CompressionLevel.Optimal).Open();
        using var writer=new StreamWriter(stream,new System.Text.UTF8Encoding(false));
        writer.Write(text);
    }
}
