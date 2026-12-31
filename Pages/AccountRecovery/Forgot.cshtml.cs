using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace GradeProgressMonitoring.Pages.AccountRecovery;

[AllowAnonymous]
[EnableRateLimiting("RecoveryRequest")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ForgotModel(PasswordRecoveryQueue queue) : PageModel
{
    [BindProperty, Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    public bool Submitted { get; private set; }

    public IActionResult OnPost()
    {
        if (!ModelState.IsValid) return Page();
        // The response is the same for valid/unknown/ineligible accounts and a busy queue.
        queue.Enqueue(Email.Trim());
        Submitted = true;
        Email = "";
        ModelState.Clear();
        return Page();
    }
}
