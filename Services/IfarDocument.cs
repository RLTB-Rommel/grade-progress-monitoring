using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace GradeProgressMonitoring.Services
{
    public static class IfarDocument
    {
        public sealed record Row(DateOnly Date, TimeOnly Start, TimeOnly End, string Subject, string Accomplishment, bool TimeNotRecorded = false);
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-PH");

        public static byte[] Build(string college, string department, string instructor, string position,
            string schoolYear, string semester, int year, int month, IReadOnlyList<Row> rows, bool evidence)
        {
            using var input = new MemoryStream(Convert.FromBase64String(IfarTemplateData.Base64));
            using var old = new ZipArchive(input, ZipArchiveMode.Read);
            XDocument doc;
            using (var s = old.GetEntry("word/document.xml")!.Open()) doc = XDocument.Load(s, LoadOptions.PreserveWhitespace);
            var body = doc.Root!.Element(W + "body")!;
            var tokens = new Dictionary<string,string> {
                ["{{COLLEGE}}"] = college, ["{{DEPARTMENT}}"] = department, ["{{SY}}"] = schoolYear,
                ["{{SEMESTER}}"] = semester, ["{{INSTRUCTOR}}"] = instructor,
                ["{{POSITION}}"] = string.IsNullOrWhiteSpace(position) ? "[NEEDS INPUT: position]" : position.Trim(),
                ["{{PERIOD}}"] = new DateTime(year, month, 1).ToString("MMMM yyyy", Culture)
            };
            foreach (var text in body.Descendants(W + "t"))
                if (tokens.TryGetValue(text.Value, out var value)) text.Value = Safe(value);
            var table = body.Elements(W + "tbl").ElementAt(1);
            var tableRows = table.Elements(W + "tr").ToArray();
            var header = tableRows[0];
            var prototype = new XElement(tableRows[1]);
            tableRows[1].Remove();
            var props = header.Element(W + "trPr");
            if (props is null) { props = new XElement(W + "trPr"); header.AddFirst(props); }
            if (props.Element(W + "tblHeader") is null) props.Add(new XElement(W+"tblHeader"));
            var ordered = rows.OrderBy(r => r.Date).ThenBy(r => r.Start).ThenBy(r => r.Subject).ToArray();
            foreach (var item in ordered)
            {
                var tr = new XElement(prototype);
                foreach (var h in tr.Descendants(W+"trHeight").ToList()) h.Remove();
                var trPr = tr.Element(W+"trPr");
                if (trPr is null) { trPr = new XElement(W+"trPr"); tr.AddFirst(trPr); }
                if (trPr.Element(W+"cantSplit") is null) trPr.Add(new XElement(W+"cantSplit"));
                // Avoid duplicate Word paragraph IDs in cloned rows.
                foreach (var att in tr.DescendantsAndSelf().Attributes().Where(a =>
                    a.Name.LocalName is "paraId" or "textId").ToList()) att.Remove();
                var cells = tr.Elements(W+"tc").ToArray();
                SetCell(cells[0], item.Date.ToString("dd",Culture) + "\n(" + item.Date.ToString("dddd",Culture) + ")");
                SetCell(cells[1], item.Subject);
                SetCell(cells[2], item.TimeNotRecorded ? "[NEEDS INPUT: actual time]" : item.Start.ToString("h:mm tt",Culture) + " – " + item.End.ToString("h:mm tt",Culture));
                SetCell(cells[3], item.Accomplishment);
                table.Add(tr);
            }
            if (ordered.Length == 0)
                throw new InvalidOperationException("Add at least one conducted class or manually recorded task.");
            var sect = body.Element(W+"sectPr")!;
            var pageNum = sect.Element(W+"pgNumType");
            if (pageNum is not null) pageNum.SetAttributeValue(W+"start",1);
            if (evidence)
            {
                sect.AddBeforeSelf(Paragraph("Photographic Evidence", true, true, true));
                for (int i=0; i<ordered.Length; i++)
                {
                    var item = ordered[i];
                    sect.AddBeforeSelf(Paragraph($"Figure {i+1}: {item.Subject.Replace("\n"," – ")} ({item.Date:MMMM d, yyyy})", false, true, false));
                    sect.AddBeforeSelf(PhotoBox());
                    sect.AddBeforeSelf(Paragraph("", false, false, false));
                }
            }
            using var output = new MemoryStream();
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
            {
                foreach (var part in old.Entries)
                {
                    using var dest = zip.CreateEntry(part.FullName, CompressionLevel.Optimal).Open();
                    if (part.FullName == "word/document.xml") doc.Save(dest, SaveOptions.DisableFormatting);
                    else { using var src = part.Open(); src.CopyTo(dest); }
                }
            }
            return output.ToArray();
        }

        private static void SetCell(XElement cell, string content)
        {
            var p = cell.Element(W+"p")!;
            var first = p.Element(W+"r");
            var rPr = first?.Element(W+"rPr");
            foreach (var other in cell.Elements(W+"p").Where(x=>x!=p).ToList()) other.Remove();
            foreach (var child in p.Elements().Where(x=>x.Name!=W+"pPr").ToList()) child.Remove();
            var run = new XElement(W+"r");
            if(rPr is not null) run.Add(new XElement(rPr));
            var parts=Safe(content).Replace("\r\n","\n").Replace("\r","\n").Split('\n');
            for(int i=0;i<parts.Length;i++)
            {
                if(i>0) run.Add(new XElement(W+"br"));
                run.Add(new XElement(W+"t",new XAttribute(XNamespace.Xml+"space","preserve"),parts[i]));
            }
            p.Add(run);
        }
        private static string Safe(string? s)
        {
            var b=new System.Text.StringBuilder();
            foreach(var rune in (s??"").EnumerateRunes())
            {
                int v=rune.Value;
                if(v==9||v==10||v==13||(v>=32&&v<=0xD7FF)||(v>=0xE000&&v<=0xFFFD)||(v>=0x10000&&v<=0x10FFFF))
                    b.Append(rune.ToString());
            }
            return b.ToString();
        }
        private static XElement Paragraph(string value, bool bold, bool keepNext, bool pageBreak)
        {
            return new XElement(W+"p",
                new XElement(W+"pPr",
                    keepNext ? new XElement(W+"keepNext") : null,
                    pageBreak ? new XElement(W+"pageBreakBefore") : null,
                    new XElement(W+"spacing",new XAttribute(W+"before",80),new XAttribute(W+"after",80))),
                new XElement(W+"r",new XElement(W+"rPr",
                    new XElement(W+"rFonts",new XAttribute(W+"ascii","Arial"),new XAttribute(W+"hAnsi","Arial")),
                    bold ? new XElement(W+"b") : null,
                    new XElement(W+"sz",new XAttribute(W+"val",bold?24:20))),
                    new XElement(W+"t",new XAttribute(XNamespace.Xml+"space","preserve"),Safe(value))));
        }
        private static XElement PhotoBox() => new(W+"tbl",
            new XElement(W+"tblPr",
                new XElement(W+"tblW",new XAttribute(W+"w",10080),new XAttribute(W+"type","dxa")),
                new XElement(W+"tblBorders",new[]{"top","left","bottom","right"}.Select(n=>
                    new XElement(W+n,new XAttribute(W+"val","single"),new XAttribute(W+"sz","4"),new XAttribute(W+"color","808080")))),
                new XElement(W+"tblLayout",new XAttribute(W+"type","fixed"))),
            new XElement(W+"tblGrid",new XElement(W+"gridCol",new XAttribute(W+"w",10080))),
            new XElement(W+"tr",new XElement(W+"trPr",new XElement(W+"cantSplit"),
                new XElement(W+"trHeight",new XAttribute(W+"val",2300),new XAttribute(W+"hRule","atLeast"))),
                new XElement(W+"tc",new XElement(W+"tcPr",
                    new XElement(W+"tcW",new XAttribute(W+"w",10080),new XAttribute(W+"type","dxa")),
                    new XElement(W+"vAlign",new XAttribute(W+"val","center"))),
                    new XElement(W+"p",new XElement(W+"pPr",new XElement(W+"jc",new XAttribute(W+"val","center"))),
                        new XElement(W+"r",new XElement(W+"rPr",new XElement(W+"color",new XAttribute(W+"val","888888"))),
                            new XElement(W+"t","[Paste photograph or screenshot here]"))))));
    }
}
