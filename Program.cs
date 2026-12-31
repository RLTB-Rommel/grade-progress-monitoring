using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.IO;

using GradeProgressMonitoring.Components;
using GradeProgressMonitoring.Components.Account;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Services;

var builder = WebApplication.CreateBuilder(args);

// ==================================================
// RAZOR PAGES + BLAZOR
// ==================================================

builder.Services.AddRazorPages();
builder.Services.AddStudentAcademicProfiles();
builder.Services.AddScoped<GradeProgressMonitoring.Services.StrideQualityService>();
builder.Services.AddPasswordRecovery();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();


// ==================================================
// AUTHENTICATION / IDENTITY
// ==================================================

builder.Services.AddCascadingAuthenticationState();

builder.Services.AddScoped<IdentityRedirectManager>();

builder.Services.AddScoped<
    AuthenticationStateProvider,
    IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme =
        IdentityConstants.ApplicationScheme;

    options.DefaultSignInScheme =
        IdentityConstants.ExternalScheme;
})
.AddIdentityCookies();


// ==================================================
// DATABASE - VERSION 2
//
// Local Development:
//     SQLite - Data/app-v2.db
//
// Production (Render):
//     PostgreSQL - Neon
//
// Development always uses SQLite to protect the
// existing production database.
// ==================================================


static bool LooksLikePostgres(string s)
{
    s = s.Trim();

    return s.StartsWith(
               "postgres://",
               StringComparison.OrdinalIgnoreCase)

        || s.StartsWith(
               "postgresql://",
               StringComparison.OrdinalIgnoreCase)

        || s.Contains(
               "Host=",
               StringComparison.OrdinalIgnoreCase);
}


static string BuildNpgsqlFromDatabaseUrl(string databaseUrl)
{
    databaseUrl = databaseUrl.Trim();

    // Accept an existing Npgsql connection string.

    if (!databaseUrl.StartsWith(
            "postgres://",
            StringComparison.OrdinalIgnoreCase)

        && !databaseUrl.StartsWith(
            "postgresql://",
            StringComparison.OrdinalIgnoreCase))
    {
        return databaseUrl;
    }

    var uri = new Uri(databaseUrl);

    var userInfo = uri.UserInfo.Split(':', 2);

    var username =
        Uri.UnescapeDataString(userInfo[0]);

    var password = userInfo.Length > 1
        ? Uri.UnescapeDataString(userInfo[1])
        : "";

    var database = uri.AbsolutePath.Trim('/');

    var query =
        Microsoft.AspNetCore.WebUtilities.QueryHelpers
            .ParseQuery(uri.Query);

    var sslMode = query.TryGetValue(
        "sslmode",
        out var ssl)
        ? ssl.ToString()
        : "Require";

    return
        $"Host={uri.Host};" +
        $"Port={(uri.Port > 0 ? uri.Port : 5432)};" +
        $"Database={database};" +
        $"Username={username};" +
        $"Password={password};" +
        $"SSL Mode={sslMode};" +
        $"Trust Server Certificate=true;" +
        $"Pooling=true;";
}


// ==================================================
// DATABASE ENVIRONMENT SELECTION
// ==================================================

if (builder.Environment.IsDevelopment())
{
    // --------------------------------------------------
    // LOCAL DEVELOPMENT DATABASE
    // --------------------------------------------------

    // Always use a separate SQLite database locally.
    // Ignore any existing PostgreSQL configuration.

    var sqliteDir = Path.Combine(
        builder.Environment.ContentRootPath,
        "Data");

    Directory.CreateDirectory(sqliteDir);

    var sqlitePath = Path.Combine(
        sqliteDir,
        "app-v2.db");

    var sqliteConn =
        $"Data Source={sqlitePath};Cache=Shared";

    builder.Services.AddDbContext<ApplicationDbContext>(
        options => options.UseSqlite(sqliteConn));

    Console.WriteLine(
        $"GPMS V2 Development Database: {sqlitePath}");
}
else
{
    // --------------------------------------------------
    // PRODUCTION DATABASE - POSTGRESQL
    // --------------------------------------------------

    var configConn =
        builder.Configuration.GetConnectionString(
            "DefaultConnection");

    var envDatabaseUrl =
        Environment.GetEnvironmentVariable(
            "DATABASE_URL");

    string? postgresConn = null;

    if (!string.IsNullOrWhiteSpace(envDatabaseUrl))
    {
        postgresConn =
            BuildNpgsqlFromDatabaseUrl(envDatabaseUrl);
    }
    else if (!string.IsNullOrWhiteSpace(configConn)
             && LooksLikePostgres(configConn))
    {
        postgresConn =
            BuildNpgsqlFromDatabaseUrl(configConn);
    }

    // Do not silently use SQLite in production.

    if (string.IsNullOrWhiteSpace(postgresConn))
    {
        throw new InvalidOperationException(
            "PostgreSQL database configuration is missing. " +
            "Please configure DATABASE_URL or DefaultConnection.");
    }

    builder.Services.AddDbContext<ApplicationDbContext>(
        options => options.UseNpgsql(postgresConn));

    Console.WriteLine(
        "GPMS Production Database: PostgreSQL");
}


builder.Services.AddDatabaseDeveloperPageExceptionFilter();


// ==================================================
// IDENTITY CONFIGURATION
// ==================================================

builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = true;

    options.Stores.SchemaVersion =
        IdentitySchemaVersions.Version2;
})
.AddRoles<IdentityRole>()
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddSignInManager()
.AddDefaultTokenProviders();


// ==================================================
// APPLICATION SERVICES
// ==================================================

builder.Services.AddScoped<GradingTemplateService>();
builder.Services.AddScoped<DepartmentHeadAssignmentService>();
builder.Services.AddScoped<CollegeSecretaryAssignmentService>();
builder.Services.AddScoped<AttendancePolicyService>();
builder.Services.AddScoped<GradingConfigurationWorkflowService>();
builder.Services.AddScoped<GradingConfigurationReviewService>();
builder.Services.AddScoped<global::GradeProgressMonitoring.Services.TeacherAssessmentService>();


// ==================================================
// DEVELOPMENT EMAIL SENDER
// ==================================================

builder.Services.AddSingleton<
    IEmailSender<ApplicationUser>,
    IdentityNoOpEmailSender>();


// ==================================================
// BUILD APPLICATION
// ==================================================

var app = builder.Build();


// ==================================================
// DATABASE INITIALIZATION AND UPGRADES
// ==================================================

await TryMigrateDbAsync(app);
await app.InitializeStudentAcademicProfilesAsync();
await app.InitializePasswordRecoveryAsync();
await app.InitializeFacultyIntroductionsAsync();
await GradeProgressMonitoring.Services.StrideQualityRegistration.InitializeStrideQualityAsync(app);


// ==================================================
// SEED IDENTITY ROLES AND ADMINISTRATOR
// ==================================================

await TrySeedIdentityAsync(app);


// ==================================================
// HTTP PIPELINE
// ==================================================

if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler(
        "/Error",
        createScopeForErrors: true);

    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found");

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();

app.UseAuthorization();
app.UseRateLimiter();

app.UseAntiforgery();

app.MapStaticAssets();

app.MapRazorPages();


// ==================================================
// CUSTOM LOGOUT ENDPOINT
// ==================================================

app.MapPost("/logout", async (

    HttpContext httpContext,

    [FromForm] string? returnUrl,

    SignInManager<ApplicationUser> signInManager) =>
{
    await signInManager.SignOutAsync();

    return Results.LocalRedirect(
        SanitizeLocalReturnUrl(returnUrl));
})
.RequireAuthorization();


// ==================================================
// IDENTITY AND BLAZOR ENDPOINTS
// ==================================================

app.MapAdditionalIdentityEndpoints();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();


// ==================================================
// RUN APPLICATION
// ==================================================

app.Run();


// ==================================================
// HELPER METHODS
// ==================================================


// ==================================================
// SANITIZE LOCAL RETURN URL
// ==================================================

static string SanitizeLocalReturnUrl(string? returnUrl)
{
    if (string.IsNullOrWhiteSpace(returnUrl))
        return "/";

    returnUrl = returnUrl.Trim();

    if (returnUrl.Contains('\\'))
    {
        return "/";
    }

    if (Uri.TryCreate(
        returnUrl,
        UriKind.Absolute,
        out _))
    {
        return "/";
    }

    if (returnUrl.StartsWith(
        "//",
        StringComparison.Ordinal))
    {
        return "/";
    }

    if (returnUrl.StartsWith(
        "~/",
        StringComparison.Ordinal))
    {
        return returnUrl;
    }

    if (!returnUrl.StartsWith(
        "/",
        StringComparison.Ordinal))
    {
        return "/" + returnUrl;
    }

    return returnUrl;
}


// ==================================================
// DATABASE MIGRATION AND UPGRADE HELPER
// ==================================================

static async Task TryMigrateDbAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();

    var logger = scope.ServiceProvider
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("StartupMigrations");

    var env = scope.ServiceProvider
        .GetRequiredService<IHostEnvironment>();


    const int maxAttempts = 5;


    for (int attempt = 1;
         attempt <= maxAttempts;
         attempt++)
    {
        try
        {
            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();


            // --------------------------------------------------
            // LOCAL DEVELOPMENT - SQLITE
            // --------------------------------------------------

            if (env.IsDevelopment() &&
                db.Database.IsSqlite())
            {
                // Create the database if it does not
                // already exist.

                await db.Database.EnsureCreatedAsync();


                // ==============================================
                // NEW: NON-DESTRUCTIVE VERSION 2 UPGRADES
                //
                // Adds missing TeacherProfiles table and indexes
                // without removing existing college, department,
                // student, or user records.
                // ==============================================

                await DevelopmentDatabaseUpgrade.ApplyAsync(db);


                logger.LogInformation(
                    "SQLite V2 development database " +
                    "initialized and upgraded.");
            }

            // --------------------------------------------------
            // PRODUCTION - POSTGRESQL
            // --------------------------------------------------

            else
            {
                await db.Database.MigrateAsync();
            }


            logger.LogInformation(
                "Database migration completed.");

            return;
        }

        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Database migration failed " +
                "(attempt {Attempt}/{Max}).",
                attempt,
                maxAttempts);


            // Retry production database connection.

            if (!env.IsDevelopment())
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(3 * attempt));

                continue;
            }


            // Fail immediately during local development.

            throw;
        }
    }


    logger.LogWarning(
        "Database migration could not be completed " +
        "after retries. App will continue running.");
}


// ==================================================
// IDENTITY SEEDING HELPER
// ==================================================

static async Task TrySeedIdentityAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();

    var logger = scope.ServiceProvider
        .GetRequiredService<ILoggerFactory>()
        .CreateLogger("StartupSeeder");

    try
    {
        await IdentitySeeder.SeedAsync(app.Services);

        logger.LogInformation(
            "Identity seeding completed.");
    }

    catch (Exception ex)
    {
        logger.LogError(
            ex,
            "Identity seeding failed.");
    }
}