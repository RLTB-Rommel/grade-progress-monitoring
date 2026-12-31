using System.Data;
using System.Data.Common;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using System.Threading.RateLimiting;
using GradeProgressMonitoring.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GradeProgressMonitoring.Services;

public static class PasswordRecoveryRegistration
{
    public static IServiceCollection AddPasswordRecovery(this IServiceCollection services)
    {
        services.AddScoped<PasswordRecoveryService>();
        services.AddSingleton<PasswordRecoveryQueue>();
        services.AddHostedService<PasswordRecoveryWorker>();
        services.AddHttpClient("PasswordRecoveryMail", client =>
        {
            client.BaseAddress = new Uri("https://api.resend.com/");
            client.Timeout = TimeSpan.FromSeconds(60);
        });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("RecoveryRequest", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 30,
                        Window = TimeSpan.FromMinutes(5),
                        QueueLimit = 0
                    }));
            options.AddPolicy("RecoveryReset", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 40,
                        Window = TimeSpan.FromMinutes(5),
                        QueueLimit = 0
                    }));
        });
        return services;
    }

    public static async Task InitializePasswordRecoveryAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>()
            .InitializeAsync();
    }
}

// Public responses never depend on whether an account exists or an email is sent.
public sealed class PasswordRecoveryQueue
{
    private readonly Channel<string> _channel = Channel.CreateBounded<string>(
        new BoundedChannelOptions(200)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait
        });

    public bool Enqueue(string email) => _channel.Writer.TryWrite(email);
    public IAsyncEnumerable<string> ReadAllAsync(CancellationToken ct) =>
        _channel.Reader.ReadAllAsync(ct);
}

public sealed class PasswordRecoveryWorker(
    PasswordRecoveryQueue queue,
    IServiceScopeFactory scopes,
    ILogger<PasswordRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>()
                    .RequestAsync(email, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Never log the email address, token, request body, or exception text.
                logger.LogWarning("Password recovery processing failed ({ExceptionType}).",
                    ex.GetType().Name);
            }
        }
    }
}

public sealed class PasswordRecoveryService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    IHttpClientFactory clients,
    IConfiguration config,
    IHostEnvironment environment,
    ILogger<PasswordRecoveryService> logger)
{
    private const int LifetimeMinutes = 30;
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static bool Matches(string? digest, string value) =>
        digest != null && digest.Length == 64 &&
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(digest), Encoding.ASCII.GetBytes(Hash(value)));

    // An independent audit table, not an EF model change. Existing migrations,
    // identities, enrollments, grades and teacher profiles are untouched.
    public async Task InitializeAsync()
    {
        await ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS "PasswordRecoveryRequests" (
                "Id" TEXT PRIMARY KEY,
                "UserId" TEXT NOT NULL,
                "EmailHash" TEXT NOT NULL,
                "StampHash" TEXT,
                "TokenHash" TEXT,
                "Status" TEXT NOT NULL,
                "RequestedAt" BIGINT NOT NULL,
                "ExpiresAt" BIGINT,
                "CompletedAt" BIGINT,
                "AdminNotice" TEXT NOT NULL
            )
            """);
        await ExecuteAsync("""
            CREATE INDEX IF NOT EXISTS "IX_PasswordRecovery_User_Time"
            ON "PasswordRecoveryRequests" ("UserId", "RequestedAt")
            """);
        await ExecuteAsync("""
            CREATE INDEX IF NOT EXISTS "IX_PasswordRecovery_Time"
            ON "PasswordRecoveryRequests" ("RequestedAt")
            """);
    }

    private async Task<bool> EligibleAsync(ApplicationUser user)
    {
        // Recovery for students and teachers only. Privileged admin accounts
        // are deliberately excluded even if they also have a teaching role.
        if (await users.IsInRoleAsync(user, "Admin")) return false;
        return await users.IsInRoleAsync(user, "Student") ||
               await users.IsInRoleAsync(user, "Teacher");
    }

    public async Task RequestAsync(string email, CancellationToken ct)
    {
        var normalized = users.NormalizeEmail(email.Trim());
        if (string.IsNullOrWhiteSpace(normalized)) return;

        // Refuse ambiguous accounts rather than guess which one to reset.
        var found = await db.Users.Where(x => x.NormalizedEmail == normalized)
            .Take(2).ToListAsync(ct);
        if (found.Count != 1) return;

        var user = found[0];
        if (!await EligibleAsync(user) || string.IsNullOrWhiteSpace(user.Email)) return;

        var now = Now;
        var id = Guid.NewGuid().ToString("N");
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var confirmed = await users.IsEmailConfirmedAsync(user);
        var stamp = await users.GetSecurityStampAsync(user);
        var emailHash = Hash(normalized);
        // Use a serializable reservation so workers cannot race past the quota.
        await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
        {
            var recent = await CountAsync("""
                SELECT COUNT(*) FROM "PasswordRecoveryRequests"
                WHERE "UserId" = @user AND "RequestedAt" >= @since
                """, ("user", user.Id), ("since", now - 120));
            var daily = await CountAsync("""
                SELECT COUNT(*) FROM "PasswordRecoveryRequests"
                WHERE "UserId" = @user AND "RequestedAt" >= @since
                """, ("user", user.Id), ("since", now - 86400));
            var global = await CountAsync("""
                SELECT COUNT(*) FROM "PasswordRecoveryRequests" WHERE "RequestedAt" >= @since
                """, ("since", now - 86400));
            // At most 45 requests/day (up to 90 email sends including admin notices).
            if (recent > 0 || daily >= 3 || global >= 45) return;

            await ExecuteAsync("""
                INSERT INTO "PasswordRecoveryRequests"
                ("Id","UserId","EmailHash","StampHash","TokenHash","Status",
                 "RequestedAt","ExpiresAt","AdminNotice")
                VALUES (@id,@user,@email,@stamp,@token,@status,@requested,@expires,@notice)
                """,
                ("id", id), ("user", user.Id), ("email", emailHash),
                ("stamp", Hash(stamp ?? "")),
                ("token", confirmed ? Hash(token) : null),
                ("status", confirmed ? "Issued" : "Needs verification"),
                ("requested", now), ("expires", confirmed ? now + LifetimeMinutes * 60 : null),
                ("notice", "Pending"));
            await tx.CommitAsync(ct);
        }

        var outcome = "Needs verification";
        if (confirmed)
        {
            var baseUrl = GetBaseUrl();
            if (baseUrl is null)
            {
                outcome = "Email not configured";
            }
            else
            {
                var link = $"{baseUrl}/account-recovery/reset#id={id}&token={token}";
                var body = "A password reset was requested for your STRIDE account.\n\n"
                    + "Open the following link to choose a new password. It expires in 30 minutes "
                    + "and can be used once.\n\n" + link
                    + "\n\nIf you did not request this, ignore this message and contact the administrator if concerned. "
                    + "Your existing password will not change unless the reset is completed.";
                outcome = await SendAsync(user.Email!, "STRIDE — password reset", body, ct);
            }

            // A reset could be completed while the email provider returns.
            await ExecuteAsync("""
                UPDATE "PasswordRecoveryRequests" SET "Status" = @status,
                    "TokenHash" = CASE WHEN @status = 'Email accepted' THEN "TokenHash" ELSE NULL END
                WHERE "Id" = @id AND "Status" = 'Issued'
                """, ("status", outcome), ("id", id));
        }

        var admin = config["PasswordRecovery:AdminEmail"];
        var adminOutcome = string.IsNullOrWhiteSpace(admin)
            ? "Dashboard only"
            : await SendAsync(admin, "STRIDE — recovery request",
                "A student or teacher submitted a password recovery request.\n"
                + "Request reference: " + id + "\nStatus: " + outcome
                + "\nSign in as administrator and open Password Recovery to review the record. "
                + "No password or reset link is included in this notification.", ct);
        await ExecuteAsync("""
            UPDATE "PasswordRecoveryRequests" SET "AdminNotice" = @notice WHERE "Id" = @id
            """, ("notice", adminOutcome), ("id", id));
    }

    public record ResetResult(bool Success, string[] Errors);
    private static ResetResult Invalid() =>
        new(false, ["This reset link is invalid, expired, or has already been used. Request a new one."]);

    public async Task<ResetResult> ResetAsync(string id, string token, string password, CancellationToken ct)
    {
        if (!Guid.TryParseExact(id, "N", out _) ||
            token.Length != 43 ||
            token.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')))
            return Invalid();

        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var entries = await QueryAsync("""
            SELECT "UserId","EmailHash","StampHash","TokenHash","Status","ExpiresAt"
            FROM "PasswordRecoveryRequests" WHERE "Id" = @id
            """, r => new
            {
                UserId = r.GetString(0), Email = r.GetString(1),
                Stamp = r.IsDBNull(2) ? null : r.GetString(2),
                Token = r.IsDBNull(3) ? null : r.GetString(3),
                Status = r.GetString(4), Expires = r.IsDBNull(5) ? 0L : r.GetInt64(5)
            }, ("id", id));
        var entry = entries.SingleOrDefault();

        if (entry is null || (entry.Status != "Email accepted" && entry.Status != "Issued") ||
            entry.Expires <= Now || !Matches(entry.Token, token)) return Invalid();

        var user = await users.FindByIdAsync(entry.UserId);
        if (user is null || !await EligibleAsync(user) || !await users.IsEmailConfirmedAsync(user) ||
            !Matches(entry.Email, users.NormalizeEmail(user.Email ?? "") ?? "") ||
            !Matches(entry.Stamp, await users.GetSecurityStampAsync(user) ?? "")) return Invalid();

        // Claim the request before modifying Identity, in the same transaction.
        var claimed = await ExecuteAsync("""
            UPDATE "PasswordRecoveryRequests"
            SET "Status" = 'Completed', "CompletedAt" = @now, "TokenHash" = NULL
            WHERE "Id" = @id AND ("Status" = 'Email accepted' OR "Status" = 'Issued')
                AND "ExpiresAt" > @now AND "TokenHash" = @token
            """, ("id", id), ("now", Now), ("token", Hash(token)));
        if (claimed != 1) return Invalid();

        // Generate the built-in Identity token only on the server.
        // The emailed token cannot be used at the standard Identity reset route.
        var identityToken = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, identityToken, password);
        if (!result.Succeeded)
        {
            await tx.RollbackAsync(ct);
            return new(false, result.Errors.Select(x => x.Description).ToArray());
        }

        await ExecuteAsync("""
            UPDATE "PasswordRecoveryRequests" SET "Status" = 'Superseded', "TokenHash" = NULL
            WHERE "UserId" = @user AND "Id" <> @id
                AND ("Status" = 'Email accepted' OR "Status" = 'Issued')
            """, ("user", user.Id), ("id", id));
        await tx.CommitAsync(ct);
        return new(true, []);
    }

    public record AuditRow(string Id, string UserId, string Email, string Status,
        long RequestedAt, long? ExpiresAt, long? CompletedAt, string AdminNotice);

    public Task<List<AuditRow>> ReadAuditAsync() => QueryAsync("""
        SELECT r."Id",r."UserId",COALESCE(u."Email",'(account unavailable)'),
            r."Status",r."RequestedAt",r."ExpiresAt",r."CompletedAt",r."AdminNotice"
        FROM "PasswordRecoveryRequests" r
        LEFT JOIN "AspNetUsers" u ON u."Id" = r."UserId"
        ORDER BY r."RequestedAt" DESC, r."Id" DESC LIMIT 100
        """, r =>
        {
            var expiration = r.IsDBNull(5) ? (long?)null : r.GetInt64(5);
            var status = r.GetString(3);
            if ((status == "Email accepted" || status == "Issued") &&
                expiration.HasValue && expiration.Value <= Now) status = "Expired";
            return new AuditRow(r.GetString(0), r.GetString(1), r.GetString(2),
                status, r.GetInt64(4), expiration,
                r.IsDBNull(6) ? null : r.GetInt64(6), r.GetString(7));
        });

    private string? GetBaseUrl()
    {
        if (!Uri.TryCreate(config["PasswordRecovery:PublicBaseUrl"], UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
            uri.AbsolutePath != "/" || (uri.IsLoopback && !environment.IsDevelopment()))
            return null;
        return uri.GetLeftPart(UriPartial.Authority);
    }

    private async Task<string> SendAsync(string recipient, string subject, string body, CancellationToken ct)
    {
        var key = config["PasswordRecovery:ResendApiKey"];
        var from = config["PasswordRecovery:From"];
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(from))
            return "Email not configured";

        try
        {
            using var client = clients.CreateClient("PasswordRecoveryMail");
            using var request = new HttpRequestMessage(HttpMethod.Post, "emails");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            request.Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(new { from, to = new[] { recipient }, subject, text = body }), Encoding.UTF8, "application/json");
            using var response = await client.SendAsync(request, ct);
            if (response.IsSuccessStatusCode) return "Email accepted";
            logger.LogWarning("Recovery mail provider returned HTTP {StatusCode}.", (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning("Recovery mail request failed ({ExceptionType}).", ex.GetType().Name);
        }
        return "Email failed";
    }

    private async Task<T> UseCommandAsync<T>(string sql, Func<DbCommand, Task<T>> action,
        params (string Name, object? Value)[] parameters)
    {
        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            foreach (var (name, value) in parameters)
            {
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@" + name;
                parameter.Value = value ?? DBNull.Value;
                // Null parameter types must be explicit for PostgreSQL.
                if (value is null)
                    parameter.DbType = name == "expires" ? DbType.Int64 : DbType.String;
                command.Parameters.Add(parameter);
            }
            return await action(command);
        }
        finally
        {
            if (opened) await db.Database.CloseConnectionAsync();
        }
    }

    private Task<int> ExecuteAsync(string sql, params (string Name, object? Value)[] p) =>
        UseCommandAsync(sql, c => c.ExecuteNonQueryAsync(), p);
    private Task<long> CountAsync(string sql, params (string Name, object? Value)[] p) =>
        UseCommandAsync(sql, async c => Convert.ToInt64(await c.ExecuteScalarAsync()), p);
    private Task<List<T>> QueryAsync<T>(string sql, Func<DbDataReader, T> read,
        params (string Name, object? Value)[] p) =>
        UseCommandAsync(sql, async c =>
        {
            var result = new List<T>();
            await using var reader = await c.ExecuteReaderAsync();
            while (await reader.ReadAsync()) result.Add(read(reader));
            return result;
        }, p);
}
