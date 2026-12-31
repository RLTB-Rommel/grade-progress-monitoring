using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace GradeProgressMonitoring.Pages.AccountRecovery;

[AllowAnonymous]
[EnableRateLimiting("RecoveryReset")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ResetModel(
    PasswordRecoveryService recovery,
    ILogger<ResetModel> logger) : PageModel
{
    [BindProperty, Required, StringLength(32)]
    public string Id { get; set; } = "";

    [BindProperty, Required, StringLength(43)]
    public string Token { get; set; } = "";

    [BindProperty, Required, StringLength(128), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [BindProperty, Required, StringLength(128), DataType(DataType.Password), Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = "";

    public bool Completed { get; private set; }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        try
        {
            var result = await recovery.ResetAsync(Id, Token, Password, ct);
            if (result.Success)
            {
                Completed = true;
                Id = Token = Password = ConfirmPassword = "";
                ModelState.Clear();
            }
            else
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, error);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Password reset failed ({ExceptionType}).", ex.GetType().Name);
            ModelState.AddModelError(string.Empty,
                "The password could not be reset. Try again or request a new link.");
        }
        Password = ConfirmPassword = "";
        return Page();
    }
}
