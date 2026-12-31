using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GradeProgressMonitoring.Pages.AccountRecovery;

[Authorize(Roles = "Admin")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AdminModel(
    PasswordRecoveryService recovery,
    UserManager<ApplicationUser> users) : PageModel
{
    public List<PasswordRecoveryService.AuditRow> Rows { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        var admin = await users.GetUserAsync(User);
        if (admin is null || !await users.IsInRoleAsync(admin, "Admin")) return Forbid();
        Rows = await recovery.ReadAuditAsync();
        return Page();
    }

    public static string PhilippineTime(long? timestamp) =>
        timestamp is long seconds
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                .ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd hh:mm tt")
            : "—";

    public static string Badge(string status) => status switch
    {
        "Completed" => "good",
        "Needs verification" or "Email failed" or "Email not configured" => "warn",
        "Email accepted" or "Issued" => "info",
        _ => "neutral"
    };
}
