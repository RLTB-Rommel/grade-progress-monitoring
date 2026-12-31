using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GradeProgressMonitoring.Services;

public sealed partial class TeacherAssessmentService
{
    private static async Task<string> RequireDevelopmentAdminAsync(ClaimsPrincipal actor, UserManager<ApplicationUser> users)
    {
        var id = actor.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (actor.Identity?.IsAuthenticated != true || !actor.IsInRole("Admin") || string.IsNullOrWhiteSpace(id))
            throw new UnauthorizedAccessException("Administrator access is required.");
        var user = await users.FindByIdAsync(id);
        if (user is null || !await users.IsInRoleAsync(user,"Admin") ||
            (users.SupportsUserLockout && await users.IsLockedOutAsync(user)))
            throw new UnauthorizedAccessException("Administrator account is not active.");
        return id;
    }

    private static DevelopmentState ReadDevelopmentState(FacultyDevelopmentPlan? plan, FacultyProfileInfo profile) =>
        plan is null ? FacultyDevelopmentRules.Empty(profile) :
        JsonSerializer.Deserialize<DevelopmentState>(plan.DataJson) ??
            throw new InvalidOperationException("The saved development plan could not be read.");

    private static async Task<DevelopmentDirectory> ReadDevelopmentDirectoryAsync(ApplicationDbContext db, bool admin, CancellationToken ct)
    {
        var providers = await db.FacultyTrainingProviders.AsNoTracking()
            .Where(p => admin || p.IsActive).OrderBy(p => p.Name).ThenBy(p => p.Id).ToListAsync(ct);
        var byId = providers.ToDictionary(p => p.Id);
        var ids = byId.Keys.ToList();
        var listings = await db.FacultyTrainingOpportunities.AsNoTracking()
            .Where(o => ids.Contains(o.ProviderId) && (admin || o.IsPublished))
            .OrderBy(o => o.Title).ThenBy(o => o.Id).ToListAsync(ct);
        var opportunities = listings.Select(o => FacultyDevelopmentRules.ToOpportunity(o,byId[o.ProviderId]));
        if (!admin) opportunities = opportunities.Where(o => FacultyDevelopmentRules.IsCurrent(o,FacultyDevelopmentRules.Today()));
        return new(providers.Select(FacultyDevelopmentRules.ToProvider).ToList(),opportunities.ToList());
    }

    private static async Task<DevelopmentWorkspace> BuildDevelopmentWorkspaceAsync(ApplicationDbContext db,
        int teacherId, FacultyProfileInfo profile, DateOnly start, CancellationToken ct)
    {
        var plans = await db.FacultyDevelopmentPlans.AsNoTracking().Where(p => p.TeacherProfileId == teacherId)
            .OrderByDescending(p => p.PeriodStart).ToListAsync(ct);
        var plan = plans.SingleOrDefault(p => p.PeriodStart == start);
        var offerings = await db.ClassOfferings.AsNoTracking().Where(o => o.TeacherProfileId == teacherId)
            .Select(o => new { o.ClassOfferingId, o.SubjectCode, o.SubjectTitle }).ToListAsync(ct);
        var ids = offerings.Select(o => o.ClassOfferingId).ToList();
        var notes = await db.FacultyMeetingReports.AsNoTracking().Where(r => ids.Contains(r.ClassOfferingId))
            .OrderByDescending(r => r.RecordedAtUtc).Take(500).ToListAsync(ct);
        var topics = notes.GroupBy(r => r.AttendanceMeetingId).Select(g => g.OrderByDescending(r => r.Revision).First())
            .OrderByDescending(r => r.RecordedAtUtc)
            .Where(r => !string.IsNullOrWhiteSpace(r.Accomplishment)).Select(r => r.Accomplishment!.Split('\n','\r')[0].Trim())
            .Where(t => t.Length > 0).Select(t => t.Length > 180 ? t[..180] : t).Distinct(StringComparer.OrdinalIgnoreCase).Take(30).ToList();
        var directory = await ReadDevelopmentDirectoryAsync(db,false,ct);
        return new(profile,start,FacultyDevelopmentRules.End(start),plan?.Revision ?? 0,ReadDevelopmentState(plan,profile),
            plans.Select(p => p.PeriodStart).ToList(),offerings.Select(o => $"{o.SubjectCode} — {o.SubjectTitle}")
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList(),
            topics,directory.Providers,directory.Opportunities,FacultyDevelopmentRules.Today());
    }

    public async Task<DevelopmentWorkspace> GetDevelopmentWorkspaceAsync(ClaimsPrincipal actor, DateOnly start, CancellationToken ct = default)
    {
        FacultyDevelopmentRules.CheckPeriod(start);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var userId = await RequireFacultyProfileActorAsync(actor,users);
        var teacher = await ReadPerformanceTeacherAsync(db,userId,ct);
        return await BuildDevelopmentWorkspaceAsync(db,teacher.Id,teacher.Profile,start,ct);
    }

    public async Task<DevelopmentDirectory> RefreshDevelopmentDirectoryAsync(ClaimsPrincipal actor,CancellationToken ct = default)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var id = await RequireFacultyProfileActorAsync(actor,users);
        _ = await ReadPerformanceTeacherAsync(db,id,ct);
        return await ReadDevelopmentDirectoryAsync(db,false,ct);
    }

    public async Task<DevelopmentWorkspace> SaveDevelopmentPlanAsync(ClaimsPrincipal actor,DateOnly start,int expectedRevision,
        DevelopmentState submitted,CancellationToken ct = default)
    {
        var state = FacultyDevelopmentRules.Validate(submitted,start,FacultyDevelopmentRules.Today());
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var userId = await RequireFacultyProfileActorAsync(actor,users);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var teacher = await ReadPerformanceTeacherAsync(db,userId,ct);
        var plans = await db.FacultyDevelopmentPlans.Where(p => p.TeacherProfileId == teacher.Id).ToListAsync(ct);
        var plan = plans.SingleOrDefault(p => p.PeriodStart == start);
        if ((plan?.Revision ?? 0) != expectedRevision)
            throw new InvalidOperationException("The IDP changed in another session. Reload before saving.");
        if (plans.Any(p => p.PeriodStart != start && p.PeriodStart <= FacultyDevelopmentRules.End(start) &&
            FacultyDevelopmentRules.End(p.PeriodStart) >= start))
            throw new InvalidOperationException("This period overlaps an existing IDP. Open the saved period instead.");
        if (plan is null && plans.Count >= 30)
            throw new InvalidOperationException("Thirty development periods are already saved. Contact support.");
        var prior = ReadDevelopmentState(plan,teacher.Profile);
        if (prior.Items.Any(p => p.Status == "Completed" && !state.Items.Any(i => i.Key == p.Key)))
            throw new InvalidOperationException("Correct the status of a completed entry and save before removing the record.");
        var directory = await ReadDevelopmentDirectoryAsync(db,false,ct);
        foreach (var i in state.Items.Where(i => i.OpportunityId.HasValue))
        {
            var old = prior.Items.FirstOrDefault(p => p.Key == i.Key && p.OpportunityId == i.OpportunityId);
            if (old is not null) continue; // Keep prior saved snapshots even when registration closes.
            var live = directory.Opportunities.SingleOrDefault(o => o.Id == i.OpportunityId.Value);
            if (live is null || i.Provider != live.Provider || i.SourceUrl != live.SourceUrl)
                throw new InvalidOperationException("A new training listing changed or is no longer current. Reload, or record an independent proposal without a catalog link.");
        }
        if (plan is null)
        {
            plan = new FacultyDevelopmentPlan { TeacherProfileId = teacher.Id, PeriodStart = start };
            db.FacultyDevelopmentPlans.Add(plan);
        }
        plan.Revision++;
        plan.DataJson = JsonSerializer.Serialize(state);
        plan.UpdatedAtUtc = DateTime.UtcNow;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateException ex) { throw new InvalidOperationException("The IDP could not be saved. Reload the period and retry.",ex); }
        return await BuildDevelopmentWorkspaceAsync(db,teacher.Id,teacher.Profile,start,ct);
    }

    public async Task SuggestTrainingProviderAsync(ClaimsPrincipal actor,string name,string website,string specializations,CancellationToken ct = default)
    {
        name = FacultyDevelopmentRules.Clean(name,200,true);
        website = FacultyDevelopmentRules.HttpsUrl(website,true);
        specializations = FacultyDevelopmentRules.Clean(specializations,500,true);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var userId = await RequireFacultyProfileActorAsync(actor,users);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var teacher = await ReadPerformanceTeacherAsync(db,userId,ct);
        var existing = await db.FacultyTrainingProviders.AsNoTracking().Select(p => new
            { p.Name,p.Website,p.SuggestedByTeacherProfileId,p.IsActive }).ToListAsync(ct);
        if (existing.Any(p => string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.Website,website,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("This provider already exists in the directory or review queue.");
        if (existing.Count(p => p.SuggestedByTeacherProfileId == teacher.Id && !p.IsActive) >= 20)
            throw new InvalidOperationException("You have 20 unpublished suggestions. Ask the catalog administrator to review them.");
        db.FacultyTrainingProviders.Add(new FacultyTrainingProvider { Name=name,Website=website,Specializations=specializations,
            IsActive=false,SuggestedByTeacherProfileId=teacher.Id,Revision=1,UpdatedAtUtc=DateTime.UtcNow });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<DevelopmentDirectory> GetDevelopmentDirectoryAdminAsync(ClaimsPrincipal actor,CancellationToken ct = default)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await RequireDevelopmentAdminAsync(actor,users);
        return await ReadDevelopmentDirectoryAsync(db,true,ct);
    }

    public async Task SaveDevelopmentProviderAsync(ClaimsPrincipal actor,DevelopmentProvider input,CancellationToken ct = default)
    {
        var name = FacultyDevelopmentRules.Clean(input.Name,200,true);
        var website = FacultyDevelopmentRules.HttpsUrl(input.Website,true);
        var tags = FacultyDevelopmentRules.Clean(input.Specializations,500,true);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await RequireDevelopmentAdminAsync(actor,users);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var providers = await db.FacultyTrainingProviders.ToListAsync(ct);
        var row = input.Id == 0 ? null : providers.SingleOrDefault(p => p.Id == input.Id);
        if ((input.Id != 0 && row is null) || (row?.Revision ?? 0) != input.Revision)
            throw new InvalidOperationException("Provider record changed. Reload before saving.");
        if (providers.Any(p => p.Id != input.Id && string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase) &&
            string.Equals(p.Website,website,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A provider with this name and website already exists.");
        if (row is null) { row = new FacultyTrainingProvider(); db.FacultyTrainingProviders.Add(row); }
        row.Name=name; row.Website=website; row.Specializations=tags; row.IsActive=input.IsActive;
        row.Revision++; row.UpdatedAtUtc=DateTime.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    public async Task SaveDevelopmentOpportunityAsync(ClaimsPrincipal actor,DevelopmentOpportunity input,
        bool verifiedNow,CancellationToken ct = default)
    {
        var title = FacultyDevelopmentRules.Clean(input.Title,250,true);
        var tags = FacultyDevelopmentRules.Clean(input.Tags,600,true);
        var source = FacultyDevelopmentRules.HttpsUrl(input.SourceUrl,true);
        if (!FacultyDevelopmentRules.Modalities.Contains(input.Delivery) ||
            new[] {input.StartDate,input.EndDate,input.RegistrationDeadline}.Any(d => d.HasValue && (d.Value.Year<2000 || d.Value.Year>2099)) ||
            (input.StartDate.HasValue && input.EndDate.HasValue && input.StartDate.Value > input.EndDate.Value))
            throw new InvalidOperationException("Select a valid training format and schedule.");
        if (input.IsPublished && !verifiedNow)
            throw new InvalidOperationException("Check the official source and confirm today's verification before publishing.");
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await RequireDevelopmentAdminAsync(actor,users);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var provider = await db.FacultyTrainingProviders.SingleOrDefaultAsync(p => p.Id == input.ProviderId,ct);
        if (provider is null || (input.IsPublished && !provider.IsActive))
            throw new InvalidOperationException("Choose an active training provider before publishing.");
        var row = input.Id == 0 ? null : await db.FacultyTrainingOpportunities.SingleOrDefaultAsync(o => o.Id == input.Id,ct);
        if ((input.Id != 0 && row is null) || (row?.Revision ?? 0) != input.Revision)
            throw new InvalidOperationException("Listing changed. Reload before saving.");
        var today = FacultyDevelopmentRules.Today();
        if (input.IsPublished && ((input.RegistrationDeadline.HasValue && input.RegistrationDeadline.Value < today) ||
            (input.EndDate.HasValue && input.EndDate.Value < today) ||
            (input.StartDate.HasValue && !input.EndDate.HasValue && input.StartDate.Value < today)))
            throw new InvalidOperationException("A closed or past listing cannot be published as current.");
        if (row is null) { row = new FacultyTrainingOpportunity(); db.FacultyTrainingOpportunities.Add(row); }
        row.ProviderId=provider.Id; row.Title=title; row.Tags=tags; row.Delivery=input.Delivery;
        row.Location=FacultyDevelopmentRules.Clean(input.Location,250); row.CostNote=FacultyDevelopmentRules.Clean(input.CostNote,150);
        row.CertificateNote=FacultyDevelopmentRules.Clean(input.CertificateNote,250); row.CpdNote=FacultyDevelopmentRules.Clean(input.CpdNote,250);
        row.StartDate=input.StartDate; row.EndDate=input.EndDate; row.RegistrationDeadline=input.RegistrationDeadline;
        row.SourceUrl=source; row.IsPublished=input.IsPublished; row.VerifiedOn=input.IsPublished ? today : null;
        row.Revision++; row.UpdatedAtUtc=DateTime.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }

    // A completion is faculty-reported, not a certificate authentication or IPCR rating.
    // Returned only for the owning teacher and an actual completion date in the requested period.
    private static async Task<IReadOnlyList<DevelopmentCompletion>> ReadDevelopmentCompletionsAsync(
        ApplicationDbContext db,int teacherId,DateOnly start,DateOnly endExclusive,CancellationToken ct)
    {
        var plans = await db.FacultyDevelopmentPlans.AsNoTracking()
            .Where(p => p.TeacherProfileId == teacherId && p.PeriodStart < endExclusive).ToListAsync(ct);
        var today = FacultyDevelopmentRules.Today();
        var records = new List<DevelopmentCompletion>();
        foreach (var plan in plans.Where(p => FacultyDevelopmentRules.End(p.PeriodStart) >= start))
        {
            var state = JsonSerializer.Deserialize<DevelopmentState>(plan.DataJson)
                ?? throw new InvalidOperationException("Saved professional development records could not be read.");
            foreach (var i in state.Items.Where(i => i.Status == "Completed" && i.CompletedDate.HasValue &&
                i.CompletedDate.Value >= start && i.CompletedDate.Value < endExclusive && i.CompletedDate.Value <= today))
                records.Add(new($"D:{plan.Id}:{i.Key}",i.CompletedDate!.Value,i.Activity,i.Provider,i.CompletionNote,i.EvidenceReference));
        }
        return records.OrderBy(r => r.Date).ThenBy(r => r.Key,StringComparer.Ordinal).ToList();
    }
}
