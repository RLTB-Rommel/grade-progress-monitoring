using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace GradeProgressMonitoring.Services;

/// <summary>Extends the supplied editable IPCR form, without modifying its reference criteria or rating columns.</summary>
public static class FacultyPerformanceReviewDocument
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    public static byte[] Build(IpcrWorkspace workspace, bool actualReport)
    {
        var draft = workspace.Draft;
        var state = workspace.State;
        var sourceById = workspace.Sources.ToDictionary(s => s.Key, StringComparer.Ordinal);
        var targets = FacultyPerformanceReviewRules.CurrentTargets(draft, state.CustomTargets);
        using var input = new MemoryStream(PerformanceTargetDocument.Build(draft));
        using var template = new ZipArchive(input, ZipArchiveMode.Read);
        XDocument doc;
        using (var s = template.GetEntry("word/document.xml")!.Open()) doc = XDocument.Load(s, LoadOptions.PreserveWhitespace);
        var body = doc.Root!.Element(W + "body")!;
        var note = body.Elements(W + "p").FirstOrDefault(p => p.Descendants(W + "t").Any(t => t.Value.StartsWith("DRAFT — For review", StringComparison.Ordinal)));
        if (note is null) throw new InvalidOperationException("Unexpected IPCR reference document structure.");
        var heading = actualReport
            ? "DRAFT — ACCOMPLISHMENT REPORT | Records as of " + workspace.AsOf.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : "DRAFT — TARGET SETTING";
        var noteText = heading + ". 2025 reference form; confirm current indicators, classifications and supporting documents. Ratings and signatures are not assigned by GPMS.";
        if (actualReport && state.Progress.Any(p => !FacultyPerformanceReviewRules.IsCurrent(p, targets)))
            noteText += " Outdated or removed target progress is retained in ASCEND but excluded pending review.";
        var noteRun = note.Descendants(W + "t").First();
        noteRun.Value = Safe(noteText);

        // The second native table is the supplied form's eight-column IPCR matrix.
        var table = body.Elements(W + "tbl").ElementAtOrDefault(1) ?? throw new InvalidOperationException("IPCR table not found.");
        var rows = table.Elements(W + "tr").ToArray();
        if (rows.Length != 9 || new[] { 3,4,6,7 }.Any(i => rows[i].Elements(W + "tc").Count() != 8))
            throw new InvalidOperationException("The reference IPCR matrix has an unexpected structure.");
        foreach (var (group, rowIndex) in new[] { ("A",3), ("B",4), ("C",6), ("D",7) })
        {
            if (!actualReport) continue;
            var groupTargets = targets.Where(t => t.Key.StartsWith("ref:" + group + "-", StringComparison.Ordinal)).ToList();
            if (groupTargets.Count == 0) continue; // Retain the original NEEDS INPUT prompt.
            var cells = rows[rowIndex].Elements(W + "tc").ToArray();
            var main = new List<string>();
            var remarks = new List<string>();
            foreach (var target in groupTargets)
            {
                main.Add("TARGET " + target.Objective);
                main.Add(target.Commitment);
                main.AddRange(ActualLines(state, target, sourceById));
                main.Add("");
                remarks.AddRange(EvidenceLines(state, target, sourceById));
            }
            SetCell(cells[2], main);
            AppendCell(cells[7], remarks);
        }

        if (state.CustomTargets.Count != 0)
        {
            var section = new XElement(rows[5]); // Preserve the source form's section heading style.
            SetCell(section.Element(W + "tc")!, new[] { "ADDITIONAL ASSIGNED FUNCTIONS — Proposed classification; confirm with reviewer" }, true);
            var sectionParagraph = section.Element(W + "tc")!.Element(W + "p")!;
            var sectionProps = sectionParagraph.Element(W + "pPr");
            if (sectionProps is null) { sectionProps = new XElement(W + "pPr"); sectionParagraph.AddFirst(sectionProps); }
            sectionProps.AddFirst(new XElement(W + "keepNext"));
            rows[8].AddBeforeSelf(section);
            foreach (var target in state.CustomTargets)
            {
                var row = new XElement(rows[7]);
                row.Element(W + "trPr")?.Elements(W + "trHeight").Remove();
                var cells = row.Elements(W + "tc").ToArray();
                var area = new List<string> { target.Category, target.Objective };
                if (!string.IsNullOrWhiteSpace(target.Role)) area.Insert(1, target.Role);
                SetCell(cells[0], area);
                var measure = new List<string> { target.Measure };
                if (target.Planned.HasValue) measure.Add($"Planned quantity: {Number(target.Planned.Value)} {target.Unit}");
                SetCell(cells[1], measure);
                var commitment = new List<string> { "TARGET", target.Commitment };
                if (actualReport) commitment.AddRange(ActualLines(state, target, sourceById));
                SetCell(cells[2], commitment);
                for (int i = 3; i <= 6; i++) SetCell(cells[i], new[] { "" }); // Q, E, T, A.
                var evidence = new List<string>();
                evidence.Add(string.IsNullOrWhiteSpace(target.ExpectedEvidence)
                    ? "[NEEDS INPUT: Confirm supporting-document requirements.]"
                    : "Expected supporting documents: " + target.ExpectedEvidence);
                if (actualReport) evidence.AddRange(EvidenceLines(state, target, sourceById));
                SetCell(cells[7], evidence);
                // Keep short additional rows together; long reports can flow onto following pages.
                if (new[] { area, measure, commitment, evidence }.All(ls => ls.Sum(t => t.Length + 20) <= 560))
                {
                    var trPr = row.Element(W + "trPr");
                    if (trPr is null) { trPr = new XElement(W + "trPr"); row.AddFirst(trPr); }
                    if (trPr.Element(W + "cantSplit") is null) trPr.AddFirst(new XElement(W + "cantSplit"));
                }
                rows[8].AddBeforeSelf(row);
            }
        }
        var totalProps = rows[8].Element(W + "trPr");
        if (totalProps is null) { totalProps = new XElement(W + "trPr"); rows[8].AddFirst(totalProps); }
        if (totalProps.Element(W + "cantSplit") is null) totalProps.AddFirst(new XElement(W + "cantSplit"));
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

    private static IEnumerable<string> ActualLines(IpcrReviewState state, IpcrWorkTarget target,
        Dictionary<string,IpcrSource> sources)
    {
        var p = FacultyPerformanceReviewRules.ForTarget(state, target);
        if (p is null)
        {
            yield return state.Progress.Any(x => x.Target.Key == target.Key)
                ? "ACTUAL — [NEEDS INPUT: Review progress against the revised target.]"
                : "ACTUAL — No accomplishment recorded.";
            yield break;
        }
        yield return "ACTUAL — " + p.Status + " (self-reported)";
        if (target.Planned.HasValue)
            yield return "Quantity achieved: " + (p.Actual.HasValue ? Number(p.Actual.Value) : "Not recorded") +
                " / " + Number(target.Planned.Value) + " " + target.Unit;
        foreach (var log in p.Logs.OrderBy(l => l.Date))
            yield return $"{log.Date:yyyy-MM-dd}: {log.Accomplishment}";
        int meetings = p.SourceKeys.Count(k => sources.TryGetValue(k, out var s) && s.Kind == "Conducted class");
        int consultations = p.SourceKeys.Count(k => sources.TryGetValue(k, out var s) && s.Kind == "Completed consultation");
        int training = p.SourceKeys.Count(k => sources.TryGetValue(k, out var s) && s.Kind == "Completed professional development");
        if (meetings + consultations + training > 0) yield return $"Linked ASCEND evidence: {meetings} conducted class record(s); {consultations} completed consultation record(s); {training} faculty-reported professional development completion(s).";
        if (p.Logs.Count == 0 && meetings + consultations + training == 0) yield return "No actual entry or available linked evidence recorded.";
    }

    private static IEnumerable<string> EvidenceLines(IpcrReviewState state, IpcrWorkTarget target,
        Dictionary<string,IpcrSource> sources)
    {
        var p = FacultyPerformanceReviewRules.ForTarget(state, target);
        if (p is null) yield break;
        yield return "Recorded evidence — " + target.Objective;
        foreach (var log in p.Logs.OrderBy(l => l.Date))
            if (!string.IsNullOrWhiteSpace(log.Evidence))
                yield return $"{log.Date:yyyy-MM-dd}: {log.Evidence}";
        foreach (var key in p.SourceKeys)
            yield return sources.TryGetValue(key, out var s)
                ? $"{s.Date:yyyy-MM-dd} — {s.ClassLabel}: {s.Kind}; {s.Description} (ASCEND {s.Key})"
                : $"[NEEDS INPUT: Linked evidence {key} is no longer available.]";
        if (p.Logs.All(l => string.IsNullOrWhiteSpace(l.Evidence)) && p.SourceKeys.Count == 0)
            yield return "[NEEDS INPUT: Supporting evidence not yet recorded.]";
    }

    private static string Number(decimal v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static void SetCell(XElement cell, IEnumerable<string> lines, bool bold = false)
    {
        var prototype = cell.Elements(W + "p").FirstOrDefault();
        var content = lines.ToList();
        cell.Elements().Where(e => e.Name != W + "tcPr").Remove();
        foreach (var line in content.Count == 0 ? new[] { "" } : content.ToArray())
            cell.Add(Paragraph(prototype, line, bold));
    }
    private static void AppendCell(XElement cell, IEnumerable<string> lines)
    {
        var prototype = cell.Elements(W + "p").FirstOrDefault();
        foreach (var line in lines) cell.Add(Paragraph(prototype, line, false));
    }
    private static XElement Paragraph(XElement? prototype, string text, bool bold)
    {
        var p = new XElement(W + "p");
        var pPr = prototype?.Element(W + "pPr");
        if (pPr is not null)
        {
            var copy = new XElement(pPr);
            copy.Elements().Where(e => e.Name == W + "numPr" || e.Name == W + "keepNext" ||
                e.Name == W + "keepLines" || e.Name == W + "pageBreakBefore").Remove();
            copy.Descendants(W + "b").Remove(); copy.Descendants(W + "bCs").Remove();
            p.Add(copy);
        }
        var r = new XElement(W + "r");
        var props = prototype?.Elements(W + "r").Select(r => r.Element(W + "rPr")).FirstOrDefault(x => x is not null);
        var rPr = props is null ? new XElement(W + "rPr") : new XElement(props);
        rPr.Elements(W + "b").Remove(); rPr.Elements(W + "bCs").Remove();
        if (bold) rPr.Add(new XElement(W + "b"));
        r.Add(rPr);
        var lines = Safe(text).Replace("\r\n","\n").Replace("\r","\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) r.Add(new XElement(W + "br"));
            r.Add(new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), lines[i]));
        }
        p.Add(r); return p;
    }
    private static string Safe(string text)
    {
        var b = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            int v = rune.Value;
            if (v == 9 || v == 10 || v == 13 || v >= 32 && v <= 0xD7FF ||
                v >= 0xE000 && v <= 0xFFFD || v >= 0x10000 && v <= 0x10FFFF) b.Append(rune.ToString());
        }
        return b.ToString();
    }
}
