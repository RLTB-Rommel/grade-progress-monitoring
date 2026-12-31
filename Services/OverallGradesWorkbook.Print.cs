using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using GradeProgressMonitoring.Models;
using static GradeProgressMonitoring.Services.TeacherAssessmentService;

namespace GradeProgressMonitoring.Services
{
    public static partial class OverallGradesWorkbook
    {
        // Form layout based on the supplied GRADING SHEET LEC / LAB worksheets.
        // No old student rows, fixed grade formulas, QC values, weights or signatures
        // are carried over. Current authorized data supplies every reported value.
        private const int FormLabel = 15, FormValue = 16, FormInstitution = 17, FormTitle = 18,
            FormHeader = 19, FormBody = 20, FormName = 21, FormNumber = 22,
            FormQcLabel = 23, FormQcValue = 24, FormNote = 25, FormSign = 26, FormPct = 27,
            FormSubtitle = 28, FormBorder = 29;
        private const int StudentsPerPage = 30, RowsPerPage = 50;
        private static readonly double[] FormWidths = {
            3.8867,6.3320,3.8867,3.8867,1.7773,3.8867,5.6641,3.8867,3.8867,3.8867,
            2.8867,3.8867,2.2188,3.8867,7.2188,5.0,1.1094,3.6641,2.7773,3.6641,4.2188,2.8867,2.3320
        };
        private sealed record PrintForm(string Name, int LastRow, int PageCount, bool ElectricalDepartment, XElement Worksheet);
        private static bool ActivityGroup(ComponentType type) => type == ComponentType.Activity;
        private static bool ExamGroup(ComponentType type) => type == ComponentType.MajorOrPractical;
        private static bool StandingGroup(ComponentType type) => !ActivityGroup(type) && !ExamGroup(type);

        // These are the original form's WEIGHTED POINTS, not independently calculated
        // percentages. Partial scores remain partial; the printed rating is the
        // existing grade engine's provisional equivalent, not a new final grade.
        private static decimal? GroupContribution(OverallGradeRow student, Func<ComponentType, bool> group)
        {
            if (student.Grade is null) return null;
            var entries = student.Grade.Components.Where(c => group(c.ComponentType) &&
                c.WeightedContribution.HasValue).ToArray();
            return entries.Length == 0 ? null : entries.Sum(c => c.WeightedContribution!.Value);
        }
        private static decimal? GroupWeight(OverallGradesPageData data, Func<ComponentType, bool> group)
        {
            if (data.RevisionNumber is null || data.Components.Count == 0) return null;
            return data.Components.Where(c => group(c.Type)).Sum(c => c.Weight) / 100m;
        }
        private static object? FormRating(OverallGradeRow student)
        {
            string? equivalent = student.Grade?.GradeEquivalent;
            if (string.IsNullOrWhiteSpace(equivalent)) return null;
            return decimal.TryParse(equivalent, System.Globalization.NumberStyles.Number, Inv, out var number)
                ? (object)number : equivalent;
        }
        private static PrintForm BuildPrintForm(OverallGradesPageData data, IReadOnlyList<OverallGradeRow> students)
        {
            var lecture = data.Offering.ClassType == ClassType.Lecture;
            var name = lecture ? "GRADING SHEET LEC" : "GRADING SHEET LAB";
            var meta = data.Export?.PrintMetadata;
            bool eet = meta?.DepartmentName?.Contains("Electrical Engineering Technology", StringComparison.OrdinalIgnoreCase) == true;
            var date = data.AsOf.ToOffset(TimeSpan.FromHours(8));
            int pages = Math.Max(1, (students.Count + StudentsPerPage - 1) / StudentsPerPage);
            int lastRow = pages * RowsPerPage;
            var cells = new Dictionary<(int Row, int Col), Cell>();
            var ranges = new List<string>();
            var height = new Dictionary<int, decimal>();
            void H(int r, decimal points) => height[r] = points;
            void Put(int r, int c, object? value, int style) => cells[(r, c)] = T(value, style);
            void Merge(int r1, int c1, int r2, int c2, object? value, int style, bool boxed = false)
            {
                if (r1 != r2 || c1 != c2)
                    ranges.Add(Column(c1) + r1.ToString(Inv) + ":" + Column(c2) + r2.ToString(Inv));
                Put(r1, c1, value, style);
                // Explicit styled cells around the merged range preserve the form's
                // black rules when Excel materializes the merged-cell borders.
                if (boxed)
                    for (int r = r1; r <= r2; r++)
                        for (int c = c1; c <= c2; c++)
                            if (r != r1 || c != c1) Put(r, c, null, FormBorder);
            }
            int passed = students.Count(s => s.Grade?.IsPassing == true);
            int failed = students.Count(s => s.Grade?.IsPassing == false);
            int noRating = students.Count - passed - failed;
            int incomplete = students.Count(s => s.Grade?.AllRequiredScoresPresent != true);
            bool filtered = students.Count != data.Students.Count;
            for (int page = 0; page < pages; page++)
            {
                int o = page * RowsPerPage;
                Merge(o+1, 1, o+5, 2, null, FormLabel);
                Merge(o+1, 16, o+5, 18, null, FormLabel);
                Merge(o+1, 3, o+1, 15, "Technological University of the Philippines", FormInstitution);
                Merge(o+2, 3, o+2, 15, meta?.CollegeName, FormInstitution);
                Merge(o+3, 3, o+3, 15, meta?.DepartmentName?.ToUpperInvariant(), FormTitle);
                Merge(o+4, 3, o+4, 15, eet ? "Email: eet@tup.edu.ph | Website: www.tup.edu.ph" :
                    "Website: www.tup.edu.ph", FormSubtitle);
                Merge(o+5, 3, o+5, 15, "CLASS RECORD SUMMARY", FormTitle);
                string[] labels = { "Issue No.", "Revision No.", "Page", "Date", "QC No." };
                // Issue, document revision and QC number were blank in the supplied
                // form. Never confuse these with the app's grading revision.
                object?[] values = { null, null, $"{page + 1}/{pages}", date.ToString("MM/dd/yy", Inv), null };
                for (int j = 0; j < labels.Length; j++)
                {
                    H(o+j+1, 15.6m);
                    Merge(o+j+1,19,o+j+1,21,labels[j],FormQcLabel,true);
                    Merge(o+j+1,22,o+j+1,23,values[j],FormQcValue,true);
                }
                H(o+6,4.5m);
                H(o+7,15.45m); H(o+8,15.45m); H(o+9,15.45m);
                Merge(o+7,1,o+7,4,"Subject Code",FormLabel);
                Merge(o+7,5,o+7,9,data.Offering.SubjectCode,FormValue);
                Merge(o+7,10,o+7,11,"Unit/s:",FormLabel);
                Merge(o+7,12,o+7,13,data.Offering.Units,FormValue);
                Merge(o+7,14,o+7,15,"Term:",FormLabel);
                Merge(o+7,16,o+7,19,data.Offering.Term,FormValue);
                Put(o+7,20,"SY:",FormLabel);
                Merge(o+7,21,o+7,23,data.Offering.SchoolYear,FormValue);
                Merge(o+8,1,o+8,4,"Descriptive Title",FormLabel);
                Merge(o+8,5,o+8,13,data.Offering.SubjectTitle,FormValue);
                Merge(o+8,14,o+8,15,"Days:",FormLabel);
                Merge(o+8,16,o+8,23,data.Offering.Days,FormValue);
                Merge(o+9,1,o+9,4,"Course/Yr.&Sec.",FormLabel);
                Merge(o+9,5,o+9,13,data.Offering.CourseYearSection,FormValue);
                Merge(o+9,14,o+9,15,"Time:",FormLabel);
                Merge(o+9,16,o+9,23,data.Offering.Time,FormValue);
                H(o+10,15.6m);
                string scope = filtered ? $"FILTERED: {students.Count}/{data.Students.Count} students — clear filters for full class." : $"Full displayed class: {students.Count} students.";
                Merge(o+10,1,o+10,23,"PROVISIONAL — verify before submission | " + scope,FormNote);
                H(o+11,15.45m); H(o+12,13.0m);
                Merge(o+11,1,o+12,1,"No.",FormHeader,true);
                Merge(o+11,2,o+12,5,"Student ID",FormHeader,true);
                Merge(o+11,6,o+12,14,"Student Name",FormHeader,true);
                Merge(o+11,15,o+12,17,lecture ? "Activities/\nAssignments" : "Lab Exercises",FormHeader,true);
                Merge(o+11,18,o+12,19,"Exam",FormHeader,true);
                Merge(o+11,20,o+12,21,"Class\nStanding",FormHeader,true);
                Merge(o+11,22,o+12,23,"Rating",FormHeader,true);
                for (int j = 0; j < StudentsPerPage; j++)
                {
                    int index = page * StudentsPerPage + j;
                    int r = o + 13 + j;
                    H(r,15.45m);
                    var student = index < students.Count ? students[index] : null;
                    Put(r,1,student is null ? null : index + 1,FormBody);
                    Merge(r,2,r,5,student?.StudentNo,FormBody,true);
                    Merge(r,6,r,14,student?.StudentName,FormName,true);
                    Merge(r,15,r,17,student is null ? null : GroupContribution(student,ActivityGroup),FormNumber,true);
                    Merge(r,18,r,19,student is null ? null : GroupContribution(student,ExamGroup),FormNumber,true);
                    Merge(r,20,r,21,student is null ? null : GroupContribution(student,StandingGroup),FormNumber,true);
                    Merge(r,22,r,23,student is null ? null : FormRating(student),FormNumber,true);
                }
                H(o+43,15.6m);
                Merge(o+43,1,o+43,23,"Weighted points from approved rules; blank = unavailable. Rating and totals are current, not official final grades.",FormNote);
                string[] groupNames = { lecture ? "Activities / Assignments" : "Hands-on Exercises", "Examinations", "Class Standing (other)" };
                Func<ComponentType,bool>[] groups = { ActivityGroup, ExamGroup, StandingGroup };
                for(int j=0;j<3;j++)
                {
                    H(o+44+j,15.6m);
                    Merge(o+44+j,1,o+44+j,6,groupNames[j],FormValue);
                    Merge(o+44+j,7,o+44+j,9,GroupWeight(data,groups[j]),FormPct);
                }
                H(o+47,15.6m);
                Merge(o+47,1,o+47,9,$"No rating: {noRating} | Incomplete: {incomplete}",FormNote);
                string[] countLabels = { "No. of Students", "Passed (current)", "Dropped", "Failed (current)" };
                object?[] counts = { students.Count, passed, "Not recorded", failed };
                for(int j=0;j<4;j++)
                {
                    Merge(o+44+j,10,o+44+j,17,countLabels[j],FormLabel);
                    Merge(o+44+j,18,o+44+j,23,counts[j],FormBody);
                }
                H(o+48,16.2m); H(o+49,15.6m); H(o+50,10m);
                Merge(o+48,1,o+48,9,meta?.InstructorName,FormSign);
                Merge(o+49,1,o+49,9,"Instructor",FormInstitution);
                Merge(o+48,10,o+49,23,
                    "Active grading revision: " + (data.RevisionNumber?.ToString(Inv) ?? "—") +
                    " | Class standing = other enabled components.",FormNote);
            }

            var sheetData = new XElement(N+"sheetData");
            for (int r=1;r<=lastRow;r++)
            {
                var row = new XElement(N+"row", new XAttribute("r",r),
                    new XAttribute("ht",height.GetValueOrDefault(r,15.6m)),new XAttribute("customHeight",1));
                for (int c=1;c<=23;c++)
                    if(cells.TryGetValue((r,c),out var cell)) row.Add(CellXml(cell,r,c));
                sheetData.Add(row);
            }
            var worksheet = new XElement(N+"worksheet",
                new XAttribute(XNamespace.Xmlns+"r",R),
                new XElement(N+"sheetPr",new XElement(N+"pageSetUpPr",new XAttribute("fitToPage",0))),
                new XElement(N+"dimension",new XAttribute("ref","A1:W"+lastRow.ToString(Inv))),
                new XElement(N+"sheetViews",new XElement(N+"sheetView",new XAttribute("workbookViewId",0),
                    new XAttribute("showGridLines",0),new XAttribute("tabSelected",1),
                    new XElement(N+"selection",new XAttribute("activeCell","A1"),new XAttribute("sqref","A1")))),
                new XElement(N+"sheetFormatPr",new XAttribute("defaultRowHeight",15.6)),
                new XElement(N+"cols",FormWidths.Select((w,i)=>new XElement(N+"col",
                    new XAttribute("min",i+1),new XAttribute("max",i+1),new XAttribute("width",w),
                    new XAttribute("customWidth",1)))),
                sheetData,
                new XElement(N+"mergeCells",new XAttribute("count",ranges.Count),
                    ranges.Select(refs=>new XElement(N+"mergeCell",new XAttribute("ref",refs)))),
                new XElement(N+"printOptions",new XAttribute("horizontalCentered",1),new XAttribute("gridLines",0)),
                new XElement(N+"pageMargins",new XAttribute("left",0.7),new XAttribute("right",0.7),
                    new XAttribute("top",0.75),new XAttribute("bottom",0.75),
                    new XAttribute("header",0.3),new XAttribute("footer",0.3)),
                // Manual page breaks maintain the 30-slot original form. Fixed
                // scaling (not fit-to-page) keeps those breaks honored by Excel.
                new XElement(N+"pageSetup",new XAttribute("paperSize",9),new XAttribute("orientation","portrait"),
                    new XAttribute("scale",90),new XAttribute("usePrinterDefaults",0)),
                pages>1 ? new XElement(N+"rowBreaks",new XAttribute("count",pages-1),new XAttribute("manualBreakCount",pages-1),
                    Enumerable.Range(1,pages-1).Select(p=>new XElement(N+"brk",new XAttribute("id",p*RowsPerPage),
                        new XAttribute("min",0),new XAttribute("max",22),new XAttribute("man",1)))) : null,
                new XElement(N+"drawing",new XAttribute(R+"id","rId1")));
            return new(name,lastRow,pages,eet,worksheet);
        }

        private static XElement AppendPrintStyles(XElement style)
        {
            void Append(string collection, string fragment)
            {
                var el = style.Element(N+collection) ?? throw new InvalidOperationException("Missing workbook style collection");
                var wrapper = XElement.Parse("<items xmlns=\""+N.NamespaceName+"\">"+fragment+"</items>");
                el.Add(wrapper.Elements());
                el.SetAttributeValue("count",el.Elements().Count());
            }
            // Base stylesheet has 6 fonts, 2 borders and 15 cell styles.
            Append("fonts","""
                <font><sz val="10"/><color rgb="FF000000"/><name val="Calibri"/></font>
                <font><b/><sz val="10"/><color rgb="FF000000"/><name val="Calibri"/></font>
                <font><sz val="12"/><color rgb="FF000000"/><name val="Arial Narrow"/></font>
                <font><b/><sz val="12"/><color rgb="FF000000"/><name val="Calibri"/></font>
                <font><sz val="8"/><color rgb="FF000000"/><name val="Calibri"/></font>
                """);
            Append("borders","""
                <border><left style="thin"><color rgb="FF000000"/></left><right style="thin"><color rgb="FF000000"/></right><top style="thin"><color rgb="FF000000"/></top><bottom style="thin"><color rgb="FF000000"/></bottom><diagonal/></border>
                <border><left/><right/><top/><bottom style="medium"><color rgb="FF000000"/></bottom><diagonal/></border>
                """);
            Append("cellXfs","""
                <xf numFmtId="0" fontId="6" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="0" fontId="7" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="0" fontId="8" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment horizontal="center" vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="0" fontId="9" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment horizontal="center" vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="0" fontId="7" fillId="0" borderId="2" xfId="0" applyFont="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="6" fillId="0" borderId="2" xfId="0" applyFont="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="0" fontId="6" fillId="0" borderId="2" xfId="0" applyFont="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="2" fontId="6" fillId="0" borderId="2" xfId="0" applyFont="1" applyBorder="1" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="center" vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="0" fontId="10" fillId="0" borderId="2" xfId="0" applyFont="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="0" fontId="10" fillId="0" borderId="2" xfId="0" applyFont="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="0" fontId="10" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="7" fillId="0" borderId="3" xfId="0" applyFont="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="bottom" shrinkToFit="1"/></xf>
                <xf numFmtId="10" fontId="7" fillId="0" borderId="0" xfId="0" applyFont="1" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
                <xf numFmtId="0" fontId="10" fillId="0" borderId="0" xfId="0" applyFont="1" applyAlignment="1"><alignment horizontal="center" vertical="center" shrinkToFit="1"/></xf>
                <xf numFmtId="0" fontId="6" fillId="0" borderId="2" xfId="0" applyFont="1" applyBorder="1"/>
                """);
            return style;
        }

        private static void AddPrintDrawings(ZipArchive zip, PrintForm print)
        {
            XNamespace xdr = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
            XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
            var drawing = new XElement(xdr+"wsDr",new XAttribute(XNamespace.Xmlns+"a",a),new XAttribute(XNamespace.Xmlns+"r",R));
            int id=0;
            void Picture(int row,int col,int x,int y,int w,int h,string rel,string label)
            {
                long cx=w*9525L,cy=h*9525L;
                drawing.Add(new XElement(xdr+"oneCellAnchor",
                    new XElement(xdr+"from",new XElement(xdr+"col",col),new XElement(xdr+"colOff",x*9525L),
                        new XElement(xdr+"row",row),new XElement(xdr+"rowOff",y*9525L)),
                    new XElement(xdr+"ext",new XAttribute("cx",cx),new XAttribute("cy",cy)),
                    new XElement(xdr+"pic",
                        new XElement(xdr+"nvPicPr",new XElement(xdr+"cNvPr",new XAttribute("id",++id),new XAttribute("name",label+" "+id)),
                            new XElement(xdr+"cNvPicPr",new XElement(a+"picLocks",new XAttribute("noChangeAspect",1)))),
                        new XElement(xdr+"blipFill",new XElement(a+"blip",new XAttribute(R+"embed",rel)),
                            new XElement(a+"stretch",new XElement(a+"fillRect"))),
                        new XElement(xdr+"spPr",new XElement(a+"xfrm",new XElement(a+"off",new XAttribute("x",0),new XAttribute("y",0)),
                            new XElement(a+"ext",new XAttribute("cx",cx),new XAttribute("cy",cy))),
                            new XElement(a+"prstGeom",new XAttribute("prst","rect"),new XElement(a+"avLst")))),
                    new XElement(xdr+"clientData")));
            }
            for(int p=0;p<print.PageCount;p++)
            {
                Picture(p*RowsPerPage,0,9,8,59,70,"rId1","TUP logo");
                if(print.ElectricalDepartment) Picture(p*RowsPerPage,15,7,12,65,61,"rId2","EET logo");
            }
            Add(zip,"xl/worksheets/_rels/sheet1.xml.rels",new XElement(Rel+"Relationships",Relationship("rId1","drawing","../drawings/printForm.xml")));
            Add(zip,"xl/drawings/printForm.xml",drawing);
            Add(zip,"xl/drawings/_rels/printForm.xml.rels",new XElement(Rel+"Relationships",
                Relationship("rId1","image","../media/printTup.png"),
                print.ElectricalDepartment ? Relationship("rId2","image","../media/printEet.png") : null));
            using(var stream=zip.CreateEntry("xl/media/printTup.png",CompressionLevel.Optimal).Open())
                stream.Write(Convert.FromBase64String(PrintTupLogo));
            if(print.ElectricalDepartment)
                using(var stream=zip.CreateEntry("xl/media/printEet.png",CompressionLevel.Optimal).Open())
                    stream.Write(Convert.FromBase64String(PrintEetLogo));
        }
    }
}
