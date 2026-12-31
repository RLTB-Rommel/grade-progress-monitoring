using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace GradeProgressMonitoring.Services
{
    public static class PerformanceTargetDocument
    {
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

        public static byte[] Build(TeacherAssessmentService.PerformanceDraft draft)
        {
            if (draft.CatalogVersion != FacultyPerformanceCatalog.Version)
                throw new InvalidOperationException("The reference template for this catalog is unavailable.");
            var position = Missing(draft.Profile.FacultyPosition, "current faculty position");
            var rater = Missing(draft.RaterName, "rater name");
            var raterPosition = Missing(draft.RaterPosition, "rater position");
            var values = new Dictionary<string,string>
            {
                ["{{NAME_UPPER}}"] = draft.Profile.InstructorName.ToUpperInvariant(),
                ["{{NAME}}"] = draft.Profile.InstructorName,
                ["{{POSITION_UPPER}}"] = position.ToUpperInvariant(),
                ["{{POSITION}}"] = position,
                ["{{DEPARTMENT_COLLEGE}}"] = draft.Profile.Department + " — " + draft.Profile.College,
                ["{{PERIOD}}"] = FacultyPerformanceCatalog.PeriodLabel(draft.Year, draft.Half),
                ["{{RATER_UPPER}}"] = rater.ToUpperInvariant(),
                ["{{RATER}}"] = rater,
                ["{{RATER_POSITION}}"] = raterPosition
            };
            foreach (var group in FacultyPerformanceCatalog.Groups)
            {
                var targets = draft.Targets.Where(t => t.GroupId == group.Id).ToList();
                values["{{TARGET_" + group.Id + "}}"] = targets.Count == 0
                    ? "[NEEDS INPUT: Confirm applicable targets, or confirm not applicable with the reviewer.]"
                    : string.Join("\n\n", targets.Select(t => TargetLabel(t) + " — " + t.Commitment));
            }

            using var input = new MemoryStream(Convert.FromBase64String(PerformanceTargetTemplateData.Base64));
            using var template = new ZipArchive(input, ZipArchiveMode.Read);
            XDocument doc;
            using (var s = template.GetEntry("word/document.xml")!.Open())
                doc = XDocument.Load(s, LoadOptions.PreserveWhitespace);
            var nodes = doc.Descendants(W+"t").Where(t => values.ContainsKey(t.Value)).ToArray();
            foreach (var node in nodes) ReplaceText(node, Safe(values[node.Value]));
            using var output = new MemoryStream();
            using (var result = new ZipArchive(output, ZipArchiveMode.Create, true))
            {
                foreach (var entry in template.Entries)
                {
                    using var dest = result.CreateEntry(entry.FullName, CompressionLevel.Optimal).Open();
                    if (entry.FullName == "word/document.xml") doc.Save(dest, SaveOptions.DisableFormatting);
                    else { using var source = entry.Open(); source.CopyTo(dest); }
                }
            }
            return output.ToArray();
        }

        private static string TargetLabel(TeacherAssessmentService.PerformanceTarget t)
        {
            if (t.IndicatorId.EndsWith("-OTHER", StringComparison.Ordinal)) return "Additional proposed commitment";
            // Source form labels E as 1, Q as 2, T as 3.
            var dimension = t.Dimension switch { "E" => "1", "Q" => "2", "T" => "3", _ => "?" };
            return $"{t.Dimension} {dimension}.{t.IndicatorId[^1]}";
        }

        private static string Missing(string? value, string field) =>
            string.IsNullOrWhiteSpace(value) ? "[NEEDS INPUT: " + field + "]" : value.Trim();

        private static void ReplaceText(XElement node, string text)
        {
            string[] lines = text.Replace("\r\n","\n").Replace("\r","\n").Split('\n');
            node.SetAttributeValue(XNamespace.Xml+"space", "preserve");
            node.Value = lines[0];
            var previous = node;
            foreach (var line in lines.Skip(1))
            {
                var br = new XElement(W+"br");
                var next = new XElement(W+"t", new XAttribute(XNamespace.Xml+"space","preserve"), line);
                previous.AddAfterSelf(br, next);
                previous = next;
            }
        }

        private static string Safe(string s)
        {
            var b = new StringBuilder();
            foreach (var rune in s.EnumerateRunes())
            {
                int v = rune.Value;
                if (v == 9 || v == 10 || v == 13 || (v >= 32 && v <= 0xD7FF) ||
                    (v >= 0xE000 && v <= 0xFFFD) || (v >= 0x10000 && v <= 0x10FFFF))
                    b.Append(rune.ToString());
            }
            return b.ToString();
        }
    }
}
