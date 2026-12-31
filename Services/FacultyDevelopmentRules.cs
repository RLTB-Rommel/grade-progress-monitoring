using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using GradeProgressMonitoring.Models;

namespace GradeProgressMonitoring.Services;

public sealed record DevelopmentDetails(string SalaryGrade, string YearsInPosition, string YearsInTup,
    string Division, string Office, string Supervisor, bool MeetCurrent, bool IncreaseCurrent,
    bool NextPosition, bool NewCompetencies, string OtherPurpose, string NoFurtherDevelopment, string Interests);
public sealed record DevelopmentItem(string Key, int? OpportunityId, string Competency, string Priority,
    string BehavioralIndicator, string Activity, string Support, string Provider, DateOnly? TargetDate,
    string SourceUrl, string Status, DateOnly? CompletedDate, string CompletionNote, string EvidenceReference);
public sealed record DevelopmentState(DevelopmentDetails Details, IReadOnlyList<DevelopmentItem> Items);
public sealed record DevelopmentProvider(int Id, int Revision, string Name, string Website, string Specializations,
    bool IsActive, bool Suggested);
public sealed record DevelopmentOpportunity(int Id, int Revision, int ProviderId, string Provider, string Title,
    string Tags, string Delivery, string Location, string CostNote, string CertificateNote, string CpdNote,
    DateOnly? StartDate, DateOnly? EndDate, DateOnly? RegistrationDeadline, string SourceUrl, bool IsPublished,
    DateOnly? VerifiedOn, bool ProviderActive);
public sealed record DevelopmentWorkspace(TeacherAssessmentService.FacultyProfileInfo Profile, DateOnly PeriodStart,
    DateOnly PeriodEnd, int Revision, DevelopmentState State, IReadOnlyList<DateOnly> SavedPeriods,
    IReadOnlyList<string> Subjects, IReadOnlyList<string> RecentTopics,
    IReadOnlyList<DevelopmentProvider> Providers, IReadOnlyList<DevelopmentOpportunity> Opportunities, DateOnly AsOf);
public sealed record DevelopmentDirectory(IReadOnlyList<DevelopmentProvider> Providers, IReadOnlyList<DevelopmentOpportunity> Opportunities);
public sealed record DevelopmentCompletion(string Key, DateOnly Date, string Activity, string Provider,
    string CompletionNote, string EvidenceReference);

public static class FacultyDevelopmentRules
{
    public static IReadOnlyList<string> Modalities { get; } = Array.AsReadOnly(new[] { "Online", "Face-to-face", "Hybrid", "Self-paced", "Not specified" });
    public static IReadOnlyList<string> Priorities { get; } = Array.AsReadOnly(new[] { "", "High", "Medium", "Low" });
    public static IReadOnlyList<string> Statuses { get; } = Array.AsReadOnly(new[] { "Planned", "In progress", "Completed", "Cancelled" });
    public static IReadOnlyList<string> NoFurtherOptions { get; } = Array.AsReadOnly(new[] { "", "Year 1", "Year 2", "Both Years" });
    public static DateOnly Today() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
    public static DateOnly End(DateOnly start) => start.AddYears(2).AddDays(-1);
    public static void CheckPeriod(DateOnly date)
    {
        if (date.Year < 2000 || date.Year > 2097)
            throw new InvalidOperationException("Choose a valid two-year development period starting between 2000 and 2097.");
    }
    public static bool InPeriod(DateOnly date, DateOnly start) => date >= start && date <= End(start);
    public static DevelopmentState Empty(TeacherAssessmentService.FacultyProfileInfo p) =>
        new(new("", "", "", "", p.Department + " — " + p.College, "", false, false, false, false, "", "", ""),
            Array.Empty<DevelopmentItem>());

    public static string Clean(string? input, int max, bool required = false)
    {
        var text = input?.Trim() ?? "";
        if (text.Length > max || text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
            throw new InvalidOperationException($"Text must contain valid characters and be no longer than {max} characters.");
        if (required && text.Length == 0) throw new InvalidOperationException("Complete the required fields before saving.");
        return text;
    }
    // Links are never fetched by the application server. Only ordinary HTTPS web links are accepted.
    public static string HttpsUrl(string? input, bool required = false)
    {
        var value = Clean(input, 800, required);
        if (value.Length == 0) return "";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrWhiteSpace(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) || uri.IsLoopback ||
            uri.HostNameType != UriHostNameType.Dns || uri.Host.IndexOf('.') < 0)
            throw new InvalidOperationException("Enter a public HTTPS link without embedded credentials.");
        return uri.AbsoluteUri;
    }
    public static bool IsCurrent(DevelopmentOpportunity o, DateOnly today) =>
        o.ProviderActive && o.IsPublished && o.VerifiedOn.HasValue &&
        o.VerifiedOn.Value <= today && o.VerifiedOn.Value >= today.AddDays(-30) &&
        (!o.RegistrationDeadline.HasValue || o.RegistrationDeadline.Value >= today) &&
        (!o.EndDate.HasValue || o.EndDate.Value >= today) &&
        (!o.StartDate.HasValue || o.EndDate.HasValue || o.StartDate.Value >= today);
    public static string ListingStatus(DevelopmentOpportunity o, DateOnly today)
    {
        if (!o.ProviderActive || !o.IsPublished) return "Unpublished / inactive";
        if (o.RegistrationDeadline.HasValue && o.RegistrationDeadline.Value < today ||
            o.EndDate.HasValue && o.EndDate.Value < today ||
            o.StartDate.HasValue && !o.EndDate.HasValue && o.StartDate.Value < today)
            return "Closed or past";
        if (!IsCurrent(o,today)) return "Needs re-verification";
        return o.RegistrationDeadline.HasValue ? "Current listing — verify registration" : "Current listing — deadline not confirmed";
    }

    public static DevelopmentState Validate(DevelopmentState state, DateOnly start, DateOnly today)
    {
        CheckPeriod(start);
        if (state is null || state.Details is null || state.Items is null || state.Items.Count > 60)
            throw new InvalidOperationException("A plan supports up to 60 development activities.");
        var d = state.Details;
        if (!NoFurtherOptions.Contains(d.NoFurtherDevelopment)) throw new InvalidOperationException("Invalid no-further-development selection.");
        if (d.NoFurtherDevelopment == "Both Years" && state.Items.Any(i => i.Status != "Cancelled"))
            throw new InvalidOperationException("Remove the no-further-development selection before entering development activities.");
        var details = new DevelopmentDetails(Clean(d.SalaryGrade,80), Clean(d.YearsInPosition,80), Clean(d.YearsInTup,80),
            Clean(d.Division,150), Clean(d.Office,200), Clean(d.Supervisor,150), d.MeetCurrent, d.IncreaseCurrent,
            d.NextPosition, d.NewCompetencies, Clean(d.OtherPurpose,250), d.NoFurtherDevelopment, Clean(d.Interests,500));
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var opportunities = new HashSet<int>();
        var items = new List<DevelopmentItem>();
        foreach (var i in state.Items)
        {
            if (i is null || !Guid.TryParseExact(i.Key,"N",out _) || !keys.Add(i.Key) ||
                !Priorities.Contains(i.Priority) || !Statuses.Contains(i.Status) ||
                (i.OpportunityId.HasValue && (i.OpportunityId.Value <= 0 || !opportunities.Add(i.OpportunityId.Value))))
                throw new InvalidOperationException("Invalid or duplicate training activity.");
            if (i.TargetDate.HasValue && !InPeriod(i.TargetDate.Value,start))
                throw new InvalidOperationException("Target dates must be inside the selected two-year period.");
            if (i.TargetDate.HasValue && d.NoFurtherDevelopment != "" &&
                (d.NoFurtherDevelopment == "Year 1" && i.TargetDate.Value < start.AddYears(1) ||
                 d.NoFurtherDevelopment == "Year 2" && i.TargetDate.Value >= start.AddYears(1)) && i.Status != "Cancelled")
                throw new InvalidOperationException("The selected no-further-development year conflicts with a planned activity.");
            var completed = i.Status == "Completed";
            if (completed && (!i.CompletedDate.HasValue || !InPeriod(i.CompletedDate.Value,start) || i.CompletedDate.Value > today))
                throw new InvalidOperationException("Record a real completion date inside the period, not in the future.");
            if (!completed && (i.CompletedDate.HasValue || !string.IsNullOrWhiteSpace(i.CompletionNote) || !string.IsNullOrWhiteSpace(i.EvidenceReference)))
                throw new InvalidOperationException("Completion details require Completed status. Clear them if the activity was not completed.");
            items.Add(new(i.Key,i.OpportunityId,Clean(i.Competency,250),i.Priority,Clean(i.BehavioralIndicator,600),
                Clean(i.Activity,400,true),Clean(i.Support,400),Clean(i.Provider,200),i.TargetDate,HttpsUrl(i.SourceUrl),
                i.Status,i.CompletedDate,Clean(i.CompletionNote,650,completed),Clean(i.EvidenceReference,400)));
        }
        return new(details,items);
    }

    public static DevelopmentProvider ToProvider(FacultyTrainingProvider p) =>
        new(p.Id,p.Revision,p.Name,p.Website,p.Specializations,p.IsActive,p.SuggestedByTeacherProfileId.HasValue);
    public static DevelopmentOpportunity ToOpportunity(FacultyTrainingOpportunity o, FacultyTrainingProvider p) =>
        new(o.Id,o.Revision,p.Id,p.Name,o.Title,o.Tags,o.Delivery,o.Location,o.CostNote,o.CertificateNote,o.CpdNote,
            o.StartDate,o.EndDate,o.RegistrationDeadline,o.SourceUrl,o.IsPublished,o.VerifiedOn,p.IsActive);

    public static int Match(string text, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return 1;
        var words = Regex.Matches(query.ToLowerInvariant(), @"[\p{L}\p{N}]{2,}")
            .Select(m => m.Value).Where(w => w is not ("in" or "the" or "and" or "of" or "for" or "to" or "with")).Distinct().Take(20);
        return words.Count(w => text.Contains(w,StringComparison.OrdinalIgnoreCase));
    }
    public static string DiscoveryLink(string? subject, string? topic)
    {
        // A short, user-visible topic hint only. No automatic external requests.
        string value = ((subject ?? "") + " " + (topic ?? "")).Replace('\r',' ').Replace('\n',' ').Trim();
        if (value.Length > 180) value = value[..180];
        return "/teacher/professional-development?topic=" + Uri.EscapeDataString(value);
    }
    public static string SearchUrl(string keywords, string? website = null, string? mode = null, string? location = null)
    {
        var site = string.IsNullOrWhiteSpace(website) ? "" : " site:" + new Uri(HttpsUrl(website,true)).IdnHost;
        var query = (keywords + " training seminar certificate " + (mode ?? "") + " " + (location ?? "") + site).Trim();
        return "https://www.google.com/search?q=" + Uri.EscapeDataString(query);
    }
}
