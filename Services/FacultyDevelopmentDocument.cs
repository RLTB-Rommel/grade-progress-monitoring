using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

namespace GradeProgressMonitoring.Services;

public static class FacultyDevelopmentDocument
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace P = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static string Input(string? value, string field) => string.IsNullOrWhiteSpace(value) ? $"[NEEDS INPUT: {field}]" : value;
    private static string Check(bool check, string label) => (check ? "[X] " : "[ ] ") + label;

    public static byte[] Build(DevelopmentWorkspace saved)
    {
        using var template = typeof(FacultyDevelopmentDocument).Assembly.GetManifestResourceStream("GradeProgressMonitoring.FacultyIdpTemplate.docx")
            ?? throw new InvalidOperationException("The IDP Word template is missing.");
        using var buffer = new MemoryStream();
        template.CopyTo(buffer);
        buffer.Position = 0;
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, true))
        {
            var doc = Read(zip,"word/document.xml");
            var rels = Read(zip,"word/_rels/document.xml.rels");
            var body = doc.Root!.Element(W+"body")!;
            var d = saved.State.Details;
            var fields = new Dictionary<string,string>
            {
                ["DRAFT"] = "DRAFT — For faculty/supervisor review; completion details are faculty-reported.",
                ["NAME"] = saved.Profile.InstructorName,
                ["PERIOD"] = $"{saved.PeriodStart:dd MMM yyyy} – {saved.PeriodEnd:dd MMM yyyy}",
                ["POSITION"] = Input(saved.Profile.FacultyPosition,"position"),
                ["DIVISION"] = Input(d.Division,"division"),
                ["SALARY"] = Input(d.SalaryGrade,"salary grade"),
                ["OFFICE"] = Input(d.Office,"office"),
                ["YEARS_POS"] = Input(d.YearsInPosition,"years in position"),
                ["YEARS_TUP"] = Input(d.YearsInTup,"years in TUP"),
                ["SUPERVISOR"] = Input(d.Supervisor,"supervisor"),
                ["YEAR1"] = Check(d.NoFurtherDevelopment=="Year 1","Year 1"),
                ["YEAR2"] = Check(d.NoFurtherDevelopment=="Year 2","Year 2"),
                ["BOTH"] = Check(d.NoFurtherDevelopment=="Both Years","Both Years"),
                ["PURPOSE12"] = Check(d.MeetCurrent,"To meet the competencies of current position.") + "\n" + Check(d.IncreaseCurrent,"To increase the level of competencies of current position."),
                ["PURPOSE3"] = Check(d.NextPosition,"To meet the competencies of the next higher position."),
                ["PURPOSE4"] = Check(d.NewCompetencies,"To acquire new competencies across different functions/position."),
                ["PURPOSE5"] = Check(!string.IsNullOrWhiteSpace(d.OtherPurpose),"Others, please specify. " + d.OtherPurpose)
            };
            foreach (var p in body.Descendants(W+"p").ToList())
            {
                var key = string.Concat(p.Descendants(W+"t").Select(t=>t.Value));
                if (key.StartsWith("{{",StringComparison.Ordinal) && key.EndsWith("}}",StringComparison.Ordinal) && fields.TryGetValue(key[2..^2], out var value))
                    SetParagraph(p,value);
            }
            var table = body.Elements(W+"tbl").Skip(1).First();
            var prototype = table.Elements(W+"tr").Last();
            int number = 0;
            foreach (var i in saved.State.Items)
            {
                var row = new XElement(prototype);
                foreach (var a in row.DescendantsAndSelf().Attributes().Where(a=>a.Name.LocalName is "paraId" or "textId").ToList()) a.Remove();
                var cells = row.Elements(W+"tc").ToArray();
                var activity = i.Activity;
                if (i.Status=="Completed")
                    activity += "\nActual: " + i.CompletionNote + "\nEvidence: " + Input(i.EvidenceReference,"evidence reference");
                string[] values = { Input(i.Competency,"competency gap"), Input(i.Priority,"priority"), Input(i.BehavioralIndicator,"behavioral indicator"),
                    activity, Input(i.Support,"support needed"), Input(i.Provider,"trainer/provider"),
                    "Target: " + (i.TargetDate?.ToString("dd MMM yyyy") ?? "[NEEDS INPUT]") + "\n" + i.Status +
                    (i.CompletedDate.HasValue ? "\nCompleted: "+i.CompletedDate.Value.ToString("dd MMM yyyy") : "") };
                for (int c=0;c<cells.Length;c++) SetCell(cells[c],values[c]);
                if (!string.IsNullOrWhiteSpace(i.SourceUrl))
                {
                    string id="rIdGPMSDevelopment"+(++number);
                    rels.Root!.Add(new XElement(P+"Relationship",new XAttribute("Id",id),
                        new XAttribute("Type","http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink"),
                        new XAttribute("Target",FacultyDevelopmentRules.HttpsUrl(i.SourceUrl,true)),new XAttribute("TargetMode","External")));
                    cells[5].Add(new XElement(W+"p",new XElement(W+"hyperlink",new XAttribute(R+"id",id),
                        new XElement(W+"r",new XElement(W+"rPr",new XElement(W+"color",new XAttribute(W+"val","0563C1")),
                        new XElement(W+"u",new XAttribute(W+"val","single"))),new XElement(W+"t","Source link")))));
                }
                table.Add(row);
            }
            if (saved.State.Items.Count==0) SetCell(prototype.Elements(W+"tc").ElementAt(3),
                d.NoFurtherDevelopment=="Both Years" ? "No further development selected" : "[NEEDS INPUT: development activity]");
            else prototype.Remove();
            Write(zip,"word/document.xml",doc);
            Write(zip,"word/_rels/document.xml.rels",rels);
        }
        return buffer.ToArray();
    }
    private static XDocument Read(ZipArchive zip,string name)
    {
        using var s=zip.GetEntry(name)!.Open();
        return XDocument.Load(s,LoadOptions.PreserveWhitespace);
    }
    private static void Write(ZipArchive zip,string name,XDocument doc)
    {
        zip.GetEntry(name)!.Delete();
        using var s=zip.CreateEntry(name,CompressionLevel.Optimal).Open();
        doc.Save(s,SaveOptions.DisableFormatting);
    }
    private static void SetCell(XElement cell,string text)
    {
        var p=cell.Element(W+"p")!;
        foreach (var other in cell.Elements().Where(e=>e.Name!=W+"tcPr" && e!=p).ToList()) other.Remove();
        SetParagraph(p,text);
    }
    private static void SetParagraph(XElement p,string text)
    {
        var props=p.Element(W+"r")?.Element(W+"rPr");
        var run=new XElement(W+"r");
        if(props is not null) run.Add(new XElement(props));
        foreach(var e in p.Elements().Where(e=>e.Name!=W+"pPr").ToList())e.Remove();
        foreach(var (line,index) in text.Replace("\r","").Split('\n').Select((line,index)=>(line,index)))
        {
            if(index!=0)run.Add(new XElement(W+"br"));
            run.Add(new XElement(W+"t",new XAttribute(XNamespace.Xml+"space","preserve"),line));
        }
        p.Add(run);
    }
}
