using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;

namespace GradeProgressMonitoring.Data;

public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        var environment = scope.ServiceProvider
            .GetRequiredService<IHostEnvironment>();


        // ==================================================
        // SYSTEM ROLES - VERSION 2
        // ==================================================

        string[] roles =
        [
            "Admin",
            "Teacher",
            "Checker",
            "Student"
        ];


        // ==================================================
        // CREATE MISSING ROLES
        // ==================================================

        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(
                    new IdentityRole(role));

                if (!result.Succeeded)
                {
                    var errors = string.Join(
                        "; ",
                        result.Errors.Select(e => e.Description));

                    throw new InvalidOperationException(
                        $"Failed to create role {role}: {errors}");
                }

                Console.WriteLine(
                    $"Identity role created: {role}");
            }
        }


        // ==================================================
        // ADMINISTRATOR CONFIGURATION
        // ==================================================

        var adminEmail =
            Environment.GetEnvironmentVariable("ADMIN_EMAIL");

        if (string.IsNullOrWhiteSpace(adminEmail))
        {
            if (environment.IsDevelopment())
            {
                adminEmail = "admin@gradeprogress.local";
            }
            else
            {
                throw new InvalidOperationException(
                    "ADMIN_EMAIL must be configured in production.");
            }
        }


        // ==================================================
        // FIND EXISTING ADMINISTRATOR
        // ==================================================

        var adminUser =
            await userManager.FindByEmailAsync(adminEmail);


        // ==================================================
        // CREATE ADMINISTRATOR IF NOT FOUND
        // ==================================================

        if (adminUser is null)
        {
            var adminPassword =
                Environment.GetEnvironmentVariable("ADMIN_PASSWORD");

            if (string.IsNullOrWhiteSpace(adminPassword))
            {
                throw new InvalidOperationException(
                    "ADMIN_PASSWORD must be configured " +
                    "when creating a new administrator.");
            }

            adminUser = new ApplicationUser
            {
                UserName = adminEmail,

                Email = adminEmail,

                EmailConfirmed = true
            };

            var create = await userManager.CreateAsync(
                adminUser,
                adminPassword);

            if (!create.Succeeded)
            {
                var errors = string.Join(
                    "; ",
                    create.Errors.Select(e => e.Description));

                throw new InvalidOperationException(
                    $"Failed to create admin user: {errors}");
            }

            Console.WriteLine(
                "Administrator account created.");
        }


        // ==================================================
        // ENSURE ADMINISTRATOR ROLE
        // ==================================================

        if (!await userManager.IsInRoleAsync(adminUser, "Admin"))
        {
            var result = await userManager.AddToRoleAsync(
                adminUser,
                "Admin");

            if (!result.Succeeded)
            {
                var errors = string.Join(
                    "; ",
                    result.Errors.Select(e => e.Description));

                throw new InvalidOperationException(
                    $"Failed to assign administrator role: {errors}");
            }
        }

        Console.WriteLine(
            "GPMS V2 identity roles initialized successfully.");
    }
}