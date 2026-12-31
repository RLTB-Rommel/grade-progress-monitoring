using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using GradeProgressMonitoring.Models;
using static GradeProgressMonitoring.Services.TeacherAssessmentService;

namespace GradeProgressMonitoring.Services
{
    // Read-only snapshot of the current authorized, filtered class record.
    // No Excel formulas can override approved grades or score calculations.
    public static partial class OverallGradesWorkbook
    {
        private static readonly XNamespace N = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
        private static readonly XNamespace Ct = "http://schemas.openxmlformats.org/package/2006/content-types";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private const int Text = 1, Number = 2, Percent = 3, Header = 4, Title = 5, Meta = 6,
            Note = 7, Good = 8, Bad = 9, Warn = 10, Muted = 11, Strong = 12, StrongPercent = 13, Integer = 14;

        private sealed record Cell(object? Value, int Style = Text);
        private sealed record Field(string Name, double Width);
        private sealed class Sheet
        {
            public string Name { get; }
            public Field[] Fields { get; }
            public int FrozenColumns { get; }
            public List<Cell[]> Rows { get; } = new();
            public Sheet(string name, IEnumerable<Field> fields, int frozenColumns)
            { Name = name; Fields = fields.ToArray(); FrozenColumns = frozenColumns; }
        }

        private static Cell T(object? v, int style = Text) => new(v, style);
        private static Cell Num(decimal? v) => new(v, Number);
        private static Cell Count(int? v) => new(v, Integer);
        private static Cell Pct(decimal? v, bool strong = false) =>
            new(v.HasValue ? v.Value / 100m : null, strong ? StrongPercent : Percent);
        private static string F(decimal n) => n.ToString("0.##", Inv);
        private static string Short(string? s, int limit = 95) =>
            string.IsNullOrWhiteSpace(s) ? "" : s.Length <= limit ? s : s[..(limit - 1)] + "…";
        private static Field Col(string name, double width) => new(name, width);
        private static IEnumerable<Field> IdentityFields() => new[] {
            Col("No.", 7), Col("Student No.", 19), Col("Student Name", 38), Col("Section", 17) };
        private static IEnumerable<Cell> Identity(OverallGradeRow s, int index) =>
            new[] { Count(index + 1), T(s.StudentNo), T(s.StudentName), T(s.Section) };
        private static string Status(OverallGradeRow s) => s.Remarks;
        private static int StatusStyle(string s) => s switch {
            "Passing" or "Graded" or "P" or "Below threshold" => Good,
            "At risk / failing" or "Forfeited" or "A" or "For drop review" => Bad,
            "L" or "Warning" or "Review" or "Evidence requires review" => Warn,
            _ => Muted
        };

        public static byte[] Build(OverallGradesPageData data, IReadOnlyList<OverallGradeRow> rows)
        {
            var sheets = new List<Sheet>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string Unique(string requested)
            {
                var safe = new string(requested.Where(c => !char.IsControl(c) && !"[]:*?/\\".Contains(c)).ToArray()).Trim().Trim('\'');
                if (string.IsNullOrWhiteSpace(safe)) safe = "Sheet";
                if (safe.Length > 31) safe = safe[..31].TrimEnd('\'');
                string name = safe;
                int i = 1;
                while (!names.Add(name))
                {
                    var suffix = " " + (++i).ToString(Inv);
                    name = safe[..Math.Min(safe.Length, 31 - suffix.Length)].TrimEnd('\'') + suffix;
                }
                return name;
            }
            Sheet New(string name, string heading, IEnumerable<Field> fields, string notes, int frozen = 4)
            {
                var sheet = new Sheet(Unique(name), fields, frozen);
                sheet.Rows.Add(new[] { T(heading, Title) });
                sheet.Rows.Add(new[] { T(data.Offering.SubjectCode + " — " + data.Offering.SubjectTitle, Meta) });
                sheet.Rows.Add(new[] { T(data.Offering.CourseYearSection + "  |  " + data.Offering.ClassType
                    + "  |  " + data.Offering.Term + " / " + data.Offering.SchoolYear
                    + "  |  " + Convert.ToString(data.Offering.Units, Inv) + " units", Meta) });
                sheet.Rows.Add(new[] { T("Snapshot (PH): " + data.AsOf.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm:ss", Inv)
                    + "  |  Revision " + (data.RevisionNumber?.ToString(Inv) ?? "—") + "  |  " + data.ConfigurationStatus
                    + "  |  " + rows.Count.ToString(Inv) + " displayed student(s)", Meta) });
                sheet.Rows.Add(new[] { T(notes, Note) });
                sheet.Rows.Add(sheet.Fields.Select(f => T(f.Name, Header)).ToArray());
                sheets.Add(sheet);
                return sheet;
            }

            var summaryFields = IdentityFields().Concat(new[] { Col("Account linked", 13) })
                .Concat(data.Components.Select(c => Col(c.Name + "\n" + F(c.Weight) + "% weight", 21)))
                .Concat(new[] { Col("Running grade", 17), Col("Grade equivalent", 17), Col("Remarks", 27), Col("Assessed weight", 17) });
            var summary = New("Class Record Summary", "CLASS RECORD SUMMARY — PROVISIONAL", summaryFields,
                "Recorded grades only. Blank = not available or not graded. Component percentages and running standing match the system; attendance monitoring is separate. Not an official final grade.");
            for (int i = 0; i < rows.Count; i++)
            {
                var s = rows[i];
                summary.Rows.Add(Identity(s, i).Concat(new[] { T(s.Linked ? "Yes" : "No", Muted) })
                    .Concat(data.Components.Select(c => Pct(s.ComponentPercent(c.Type))))
                    .Concat(new[] { Pct(s.Standing, true), T(s.Grade?.GradeEquivalent, Strong),
                        T(Status(s), StatusStyle(Status(s))), Pct(s.Grade is null ? null : s.AssessedWeight) }).ToArray());
            }

            if (data.Export is OverallExportData export)
            {
                // Lookup by immutable item id, never by non-unique display labels.
                var byStudent = export.StudentDetails.ToDictionary(x => x.Key,
                    x => x.Value.ToDictionary(d => d.ItemId));
                OverallAssessmentRow? Detail(OverallGradeRow s, OverallAssessmentRow item) =>
                    byStudent.TryGetValue(s.EnrollmentId, out var map) && map.TryGetValue(item.ItemId, out var detail)
                        ? detail : null;

                // Attendance records are separate from the numerical grade calculation.
                var visible = export.Meetings.Where(m => m.Status == AttendanceMeetingStatus.Conducted ||
                    m.Status == AttendanceMeetingStatus.Cancelled).ToArray();
                var attendance = New("Attendance", "ATTENDANCE MONITORING",
                    IdentityFields().Concat(visible.Select(m => Col(m.MeetingDate.ToString("MMM dd, yyyy", Inv)
                        + "\n" + m.StartTime.ToString("HH:mm", Inv) + "–" + m.EndTime.ToString("HH:mm", Inv)
                        + (m.Status == AttendanceMeetingStatus.Cancelled ? "\nCANCELLED" + (string.IsNullOrWhiteSpace(m.CancellationReason) ? "" : ": " + Short(m.CancellationReason, 25)) : ""), 22)))
                    .Concat(new[] { Col("Present", 11), Col("Late", 11), Col("Absent", 11), Col("Excused", 11),
                        Col("Unrecorded", 14), Col("Consecutive absences", 19), Col("Longest absence streak", 19),
                        Col("Policy alert", 26) }),
                    "P = present; L = late; A = absent; E = excused; blank = unrecorded. Cancelled meetings are not absences. Alerts use the assigned attendance policy, not a calculated attendance grade.");
                var attByEnrollment = export.Attendance.ToLookup(r => r.EnrollmentId);
                for (int i = 0; i < rows.Count; i++)
                {
                    var s = rows[i];
                    var records = attByEnrollment[s.EnrollmentId].ToArray();
                    var lookup = records.ToLookup(r => r.AttendanceMeetingId);
                    var byMeeting = new List<Cell>();
                    int present = 0, late = 0, absent = 0, excused = 0, unrecorded = 0;
                    bool invalid = records.GroupBy(r => r.AttendanceMeetingId).Any(g => g.Count() != 1)
                        || records.Any(r => !Enum.IsDefined(r.Status));
                    foreach (var m in visible)
                    {
                        if (m.Status == AttendanceMeetingStatus.Cancelled) { byMeeting.Add(T("—", Muted)); continue; }
                        var recorded = lookup[m.Id].ToArray();
                        if (recorded.Length > 1) { byMeeting.Add(T("Review", Warn)); continue; }
                        var status = recorded.Length == 0 ? AttendanceStatus.NotRecorded : recorded[0].Status;
                        string? code = null;
                        switch (status)
                        {
                            case AttendanceStatus.Present: code = "P"; present++; break;
                            case AttendanceStatus.Late: code = "L"; late++; break;
                            case AttendanceStatus.Absent: code = "A"; absent++; break;
                            case AttendanceStatus.ExcusedAbsence: code = "E"; excused++; break;
                            case AttendanceStatus.NotRecorded: unrecorded++; break;
                            default: invalid = true; code = "Review"; break;
                        }
                        byMeeting.Add(T(code, code is null ? Muted : StatusStyle(code)));
                    }
                    AttendanceMonitoringRules.Summary? computed = null;
                    var alert = invalid ? "Evidence requires review" :
                        export.Policy is null ? "No assigned policy" : "No conducted meetings";
                    if (!invalid && export.Policy is not null && visible.Any(m => m.Status == AttendanceMeetingStatus.Conducted))
                    {
                        try
                        {
                            computed = AttendanceMonitoringRules.Compute(export.Policy, export.Meetings, records);
                            alert = computed.Alert;
                        }
                        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
                        { invalid = true; alert = "Evidence requires review"; }
                    }
                    bool countsAvailable = !invalid && visible.Any(m => m.Status == AttendanceMeetingStatus.Conducted);
                    attendance.Rows.Add(Identity(s, i).Concat(byMeeting).Concat(new[] {
                        Count(countsAvailable ? present : null), Count(countsAvailable ? late : null),
                        Count(countsAvailable ? absent : null), Count(countsAvailable ? excused : null),
                        Count(countsAvailable ? unrecorded : null),
                        Count(computed?.ConsecutiveAbsences), Count(computed?.LongestConsecutiveAbsences),
                        T(alert, StatusStyle(alert)) }).ToArray());
                }

                foreach (var component in data.Components.Where(c => c.Type != ComponentType.Attendance))
                {
                    var items = export.Items.Where(item => item.Type == component.Type).ToArray();
                    // Enabled but not yet populated remains on the summary; no unused weeks on detail tabs.
                    if (items.Length == 0) continue;
                    var sheet = New(component.Name, component.Name.ToUpperInvariant() + " — ASSESSMENT RECORD",
                        IdentityFields().Concat(items.Select(item => Col(item.Label +
                            (string.IsNullOrWhiteSpace(item.Title) ? "" : "\n" + Short(item.Title, 60)) +
                            (item.Maximum.HasValue ? "\nOut of " + F(item.Maximum.Value) : "\n" + Short(item.Status, 40)), 25)))
                        .Concat(new[] { Col("Component %\n" + F(component.Weight) + "% weight", 22), Col("Grade evidence status", 29) }),
                        "Net raw points after approved deductions. Cancelled or suspended weeks have no numerical score; blank = awaiting grade or evidence unavailable. The final component percentage is from the system's approved calculation.");
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var s = rows[i];
                        var cells = items.Select(item => {
                            var d = Detail(s, item);
                            if (!item.Maximum.HasValue) return T(item.Status, Muted);
                            if (d?.NetScore is decimal net) return Num(net);
                            return T(null, Number);
                        });
                        sheet.Rows.Add(Identity(s, i).Concat(cells).Concat(new[] {
                            Pct(s.ComponentPercent(component.Type), true), T(s.Status, Muted) }).ToArray());
                    }

                    // A separate, roster-shaped worksheet for actual rubric activities
                    // and deadline-based reports, like the experiment sheets in the template.
                    foreach (var item in items.Where(x => x.Rubric.Count > 0 || x.DeadlinePh is not null))
                    {
                        string title = item.Label + (string.IsNullOrWhiteSpace(item.Title) ? "" : " — " + item.Title);
                        var rubric = New(component.Name + " " + item.Label, title,
                            IdentityFields().Concat(item.Rubric.Select(c => Col(Short(c.Name, 75) + "\nOut of " + F(c.Maximum), 25)))
                            .Concat(new[] { Col("Earned points", 16), Col("Maximum", 13), Col("Deadline (PH)", 23),
                                Col("Submitted (PH)", 23), Col("Days late", 13), Col("Deduction", 14), Col("Net score", 15),
                                Col("Computed %", 16), Col("Status", 27) }),
                            component.Name + " | Scores and late deductions from verified records. Blank is not zero; the net score includes the approved late policy. No recalculation in Excel.");
                        for (int i = 0; i < rows.Count; i++)
                        {
                            var s = rows[i]; var d = Detail(s, item);
                            var criteria = item.Rubric.Select((c, j) =>
                                Num(d is not null && j < d.Rubric.Count ? d.Rubric[j].Score : null));
                            var status = d?.Status ?? s.Status;
                            rubric.Rows.Add(Identity(s, i).Concat(criteria).Concat(new[] {
                                Num(d?.Earned), Num(item.Maximum), T(d?.DeadlinePh ?? item.DeadlinePh),
                                T(d?.SubmittedPh), Count(d?.DaysLate), Num(d?.Deduction), Num(d?.NetScore),
                                Pct(d?.Percent, true), T(status, StatusStyle(status)) }).ToArray());
                        }
                    }
                }
            }

            // First tab is the printable class-record summary; all previous working
            // sheets remain available and keep their existing layout.
            var print = BuildPrintForm(data, rows);
            var sheetNames = new[] { print.Name }.Concat(sheets.Select(s => s.Name)).ToArray();
            using var output = new MemoryStream();
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
            {
                var types = new XElement(Ct + "Types",
                    new XElement(Ct + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                    new XElement(Ct + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                    new XElement(Ct + "Default", new XAttribute("Extension", "png"), new XAttribute("ContentType", "image/png")),
                    OverridePart("/xl/workbook.xml", "spreadsheetml.sheet.main+xml"),
                    OverridePart("/xl/styles.xml", "spreadsheetml.styles+xml"),
                    OverridePart("/xl/drawings/printForm.xml", "drawing+xml"),
                    sheetNames.Select((name, i) => OverridePart($"/xl/worksheets/sheet{i + 1}.xml", "spreadsheetml.worksheet+xml")));
                Add(zip, "[Content_Types].xml", types);
                Add(zip, "_rels/.rels", new XElement(Rel + "Relationships", Relationship("rId1", "officeDocument", "xl/workbook.xml")));
                Add(zip, "xl/workbook.xml", new XElement(N + "workbook", new XAttribute(XNamespace.Xmlns + "r", R),
                    new XElement(N + "bookViews", new XElement(N + "workbookView", new XAttribute("activeTab", "0"))),
                    new XElement(N + "sheets", sheetNames.Select((name, i) => new XElement(N + "sheet",
                        new XAttribute("name", name), new XAttribute("sheetId", i + 1), new XAttribute(R + "id", $"rId{i + 1}")))),
                    new XElement(N + "definedNames",
                        new XElement(N + "definedName", new XAttribute("name", "_xlnm.Print_Area"),
                            new XAttribute("localSheetId", 0), "'" + print.Name + "'!$A$1:$W$" + print.LastRow.ToString(Inv)),
                        sheets.Select((s, i) => new XElement(N + "definedName", new XAttribute("name", "_xlnm.Print_Titles"),
                            new XAttribute("localSheetId", i + 1), "'" + s.Name.Replace("'", "''") + "'!$1:$6,'" +
                            s.Name.Replace("'", "''") + "'!$A:$D")))));
                Add(zip, "xl/_rels/workbook.xml.rels", new XElement(Rel + "Relationships",
                    sheetNames.Select((name, i) => Relationship($"rId{i + 1}", "worksheet", $"worksheets/sheet{i + 1}.xml")),
                    Relationship($"rId{sheetNames.Length + 1}", "styles", "styles.xml")));
                Add(zip, "xl/styles.xml", AppendPrintStyles(XElement.Parse(Styles)));
                Add(zip, "xl/worksheets/sheet1.xml", print.Worksheet);
                AddPrintDrawings(zip, print);
                for (int i = 0; i < sheets.Count; i++) Add(zip, $"xl/worksheets/sheet{i + 2}.xml", Worksheet(sheets[i]));
            }
            return output.ToArray();
        }

        private static XElement OverridePart(string path, string type) => new(Ct + "Override",
            new XAttribute("PartName", path), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument." + type));
        private static XElement Relationship(string id, string type, string target) => new(Rel + "Relationship",
            new XAttribute("Id", id), new XAttribute("Type", R.NamespaceName + "/" + type), new XAttribute("Target", target));
        private static string Column(int n)
        {
            string s = "";
            while (n > 0) { n--; s = (char)('A' + n % 26) + s; n /= 26; }
            return s;
        }
        private static string XmlSafe(string s)
        {
            // Invalid XML characters removed without destroying valid surrogate pairs.
            var b = new StringBuilder();
            foreach (var rune in s.EnumerateRunes())
            {
                int v = rune.Value;
                if (v == 9 || v == 10 || v == 13 || (v >= 32 && v <= 0xD7FF) ||
                    (v >= 0xE000 && v <= 0xFFFD) || (v >= 0x10000 && v <= 0x10FFFF))
                    b.Append(rune.ToString());
                if (b.Length >= 32760) break;
            }
            return b.ToString();
        }
        private static XElement CellXml(Cell cell, int row, int col)
        {
            var x = new XElement(N + "c", new XAttribute("r", Column(col) + row.ToString(Inv)),
                new XAttribute("s", cell.Style));
            if (cell.Value is decimal or int or long or double)
                x.Add(new XElement(N + "v", Convert.ToString(cell.Value, Inv)));
            else if (cell.Value is not null)
            {
                x.Add(new XAttribute("t", "inlineStr"));
                x.Add(new XElement(N + "is", new XElement(N + "t",
                    new XAttribute(XNamespace.Xml + "space", "preserve"), XmlSafe(Convert.ToString(cell.Value, Inv) ?? ""))));
            }
            return x;
        }
        private static XElement Worksheet(Sheet s)
        {
            int cols = s.Fields.Length, last = s.Rows.Count;
            string end = Column(cols);
            string pane = Column(s.FrozenColumns + 1) + "7";
            var sheetData = new XElement(N + "sheetData");
            for (int i = 0; i < last; i++)
            {
                int r = i + 1;
                var row = new XElement(N + "row", new XAttribute("r", r),
                    new XAttribute("ht", r switch { 1 => 30, 2 => 25, 3 or 4 => 23, 5 => 40, 6 => 72, _ => 29 }),
                    new XAttribute("customHeight", 1));
                if (r <= 5)
                    for (int c = 1; c <= cols; c++)
                        row.Add(CellXml(c == 1 ? s.Rows[i][0] : T(null, s.Rows[i][0].Style), r, c));
                else
                    for (int c = 1; c <= cols; c++) row.Add(CellXml(s.Rows[i][c - 1], r, c));
                sheetData.Add(row);
            }
            return new XElement(N + "worksheet",
                new XElement(N + "sheetPr", new XElement(N + "pageSetUpPr", new XAttribute("fitToPage", 1))),
                new XElement(N + "dimension", new XAttribute("ref", "A1:" + end + last.ToString(Inv))),
                new XElement(N + "sheetViews", new XElement(N + "sheetView",
                    new XAttribute("workbookViewId", 0), new XAttribute("showGridLines", 0),
                    new XElement(N + "pane", new XAttribute("xSplit", s.FrozenColumns), new XAttribute("ySplit", 6),
                        new XAttribute("topLeftCell", pane), new XAttribute("activePane", "bottomRight"), new XAttribute("state", "frozen")),
                    new XElement(N + "selection", new XAttribute("pane", "bottomRight"), new XAttribute("activeCell", pane), new XAttribute("sqref", pane)))),
                new XElement(N + "sheetFormatPr", new XAttribute("defaultRowHeight", 29)),
                new XElement(N + "cols", s.Fields.Select((f, i) => new XElement(N + "col", new XAttribute("min", i + 1),
                    new XAttribute("max", i + 1), new XAttribute("width", f.Width.ToString(Inv)), new XAttribute("customWidth", 1)))),
                sheetData,
                new XElement(N + "autoFilter", new XAttribute("ref", "A6:" + end + last.ToString(Inv))),
                new XElement(N + "mergeCells", new XAttribute("count", 5), Enumerable.Range(1, 5).Select(r =>
                    new XElement(N + "mergeCell", new XAttribute("ref", "A" + r + ":" + end + r)))),
                new XElement(N + "pageMargins", new XAttribute("left", "0.25"), new XAttribute("right", "0.25"),
                    new XAttribute("top", "0.35"), new XAttribute("bottom", "0.35"), new XAttribute("header", "0.15"), new XAttribute("footer", "0.15")),
                new XElement(N + "pageSetup", new XAttribute("paperSize", 9), new XAttribute("orientation", "landscape"),
                    new XAttribute("fitToWidth", cols > 16 ? 0 : 1), new XAttribute("fitToHeight", 0)));
        }
        private static void Add(ZipArchive zip, string path, XElement xml)
        {
            using var stream = zip.CreateEntry(path, CompressionLevel.Optimal).Open();
            using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false });
            new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), xml).Save(writer);
        }

        private const string Styles = """
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <fonts count="6">
                <font><sz val="11"/><color rgb="FF253B2D"/><name val="Calibri"/></font>
                <font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
                <font><b/><sz val="18"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
                <font><b/><sz val="11"/><color rgb="FF254A32"/><name val="Calibri"/></font>
                <font><sz val="10"/><color rgb="FF53695A"/><name val="Calibri"/></font>
                <font><b/><sz val="11"/><color rgb="FF9A2626"/><name val="Calibri"/></font>
              </fonts>
              <fills count="8">
                <fill><patternFill patternType="none"/></fill>
                <fill><patternFill patternType="gray125"/></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FF548235"/><bgColor indexed="64"/></patternFill></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FF31572C"/><bgColor indexed="64"/></patternFill></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FFE8F0E3"/><bgColor indexed="64"/></patternFill></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FFFFE4E2"/><bgColor indexed="64"/></patternFill></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FFFFF2CE"/><bgColor indexed="64"/></patternFill></fill>
                <fill><patternFill patternType="solid"><fgColor rgb="FFF4F7F2"/><bgColor indexed="64"/></patternFill></fill>
              </fills>
              <borders count="2">
                <border><left/><right/><top/><bottom/><diagonal/></border>
                <border><left style="thin"><color rgb="FFD8E1D4"/></left><right style="thin"><color rgb="FFD8E1D4"/></right><top style="thin"><color rgb="FFD8E1D4"/></top><bottom style="thin"><color rgb="FFD8E1D4"/></bottom><diagonal/></border>
              </borders>
              <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
              <cellXfs count="15">
                <xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>
                <xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1" applyAlignment="1"><alignment vertical="center" wrapText="1"/></xf>
                <xf numFmtId="2" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
                <xf numFmtId="10" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
                <xf numFmtId="0" fontId="1" fillId="2" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="2" fillId="3" borderId="0" xfId="0" applyFont="1" applyFill="1" applyAlignment="1"><alignment vertical="center" indent="1"/></xf>
                <xf numFmtId="0" fontId="3" fillId="4" borderId="0" xfId="0" applyFont="1" applyFill="1" applyAlignment="1"><alignment vertical="center" indent="1"/></xf>
                <xf numFmtId="0" fontId="4" fillId="7" borderId="0" xfId="0" applyFont="1" applyFill="1" applyAlignment="1"><alignment vertical="center" wrapText="1" indent="1"/></xf>
                <xf numFmtId="0" fontId="3" fillId="4" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="5" fillId="5" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="0" fillId="6" borderId="1" xfId="0" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="4" fillId="7" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center" wrapText="1"/></xf>
                <xf numFmtId="0" fontId="3" fillId="4" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
                <xf numFmtId="10" fontId="3" fillId="4" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyNumberFormat="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
                <xf numFmtId="1" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>
              </cellXfs>
              <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            </styleSheet>
            """;
    }
}
