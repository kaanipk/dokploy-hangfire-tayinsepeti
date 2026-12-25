using System.Security.Claims;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TayinSepeti.Hangfire.Auth;
using TayinSepeti.Hangfire.Data;
using TayinSepeti.Hangfire.Jobs;
using TayinSepeti.Hangfire.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("ConnectionStrings:DefaultConnection bulunamadı.");
}

var hangfireSchema = builder.Configuration["Hangfire:SchemaName"] ?? "hangfire";

// Forwarded headers for Traefik / Cloudflare HTTPS termination
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// Persist DataProtection keys so cookies survive container restarts when mounted
var keyDirPath = "/app/keys";
try
{
    Directory.CreateDirectory(keyDirPath);
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(keyDirPath))
        .SetApplicationName("TayinSepeti.Hangfire");
}
catch
{
    builder.Services.AddDataProtection()
        .SetApplicationName("TayinSepeti.Hangfire");
}

// PostgreSQL Identity + Payments DbContext
builder.Services.AddDbContext<HangfireDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql =>
    {
        npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
    })
    .UseSnakeCaseNamingConvention());

builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromDays(5);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;
    options.User.RequireUniqueEmail = false;
})
.AddRoles<IdentityRole>()
.AddEntityFrameworkStores<HangfireDbContext>()
.AddDefaultTokenProviders();

builder.Services.AddAntiforgery();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "tayin_hangfire_auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/access-denied";
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization();

// Hangfire backed by PostgreSQL (isolated schema)
builder.Services.AddHangfire(config =>
    config.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(
            options => options.UseNpgsqlConnection(connectionString),
            new PostgreSqlStorageOptions
            {
                SchemaName = hangfireSchema,
                PrepareSchemaIfNecessary = true
            }));

builder.Services.AddHangfireServer(options =>
{
    options.WorkerCount = 2;
    options.ServerName = "tayinsepeti-hangfire";
});

builder.Services.Configure<NetGsmSettings>(builder.Configuration.GetSection(NetGsmSettings.SectionName));
builder.Services.AddHttpClient<NetGsmSmsService>();
builder.Services.AddScoped<PremiumRoleExpirationJob>();
builder.Services.AddScoped<PendingMatchReminderJob>();

var app = builder.Build();

app.UseForwardedHeaders();
app.UseAuthentication();
app.UseAuthorization();

// Enforce Admin-only guard before Hangfire Dashboard middleware
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/hangfire", StringComparison.OrdinalIgnoreCase))
    {
        if (context.User.Identity?.IsAuthenticated != true)
        {
            context.Response.Redirect("/login");
            return;
        }

        if (!context.User.IsInRole(RoleNames.Admin))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.WriteAsync(LoginPages.RenderAccessDenied());
            return;
        }
    }

    await next();
});

app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    DashboardTitle = "Tayin Sepeti — Hangfire",
    AppPath = "/logout",
    Authorization = [new AdminDashboardAuthorizationFilter()]
});

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.MapGet("/", (HttpContext ctx) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true && ctx.User.IsInRole(RoleNames.Admin))
    {
        return Results.Redirect("/hangfire");
    }
    return Results.Redirect("/login");
});

app.MapGet("/login", (HttpContext ctx, IAntiforgery antiforgery) =>
{
    if (ctx.User.Identity?.IsAuthenticated == true && ctx.User.IsInRole(RoleNames.Admin))
    {
        return Results.Redirect("/hangfire");
    }

    var tokens = antiforgery.GetAndStoreTokens(ctx);
    return Results.Content(
        LoginPages.RenderLogin(tokens.FormFieldName, tokens.RequestToken ?? string.Empty),
        "text/html; charset=utf-8");
});

app.MapPost("/login", async (
    HttpContext ctx,
    IAntiforgery antiforgery,
    UserManager<ApplicationUser> userManager,
    HangfireDbContext db) =>
{
    try
    {
        await antiforgery.ValidateRequestAsync(ctx);
    }
    catch (AntiforgeryValidationException)
    {
        var fresh = antiforgery.GetAndStoreTokens(ctx);
        return Results.Content(
            LoginPages.RenderLogin(
                fresh.FormFieldName,
                fresh.RequestToken ?? string.Empty,
                "Güvenlik doğrulaması başarısız oldu. Lütfen tekrar deneyin."),
            "text/html; charset=utf-8",
            statusCode: StatusCodes.Status400BadRequest);
    }

    var form = await ctx.Request.ReadFormAsync();
    var identifier = form["identifier"].ToString().Trim();
    var password = form["password"].ToString();

    if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrEmpty(password))
    {
        var fresh = antiforgery.GetAndStoreTokens(ctx);
        return Results.Content(
            LoginPages.RenderLogin(
                fresh.FormFieldName,
                fresh.RequestToken ?? string.Empty,
                "Lütfen e-posta/telefon ve şifre alanlarını doldurun.",
                identifier),
            "text/html; charset=utf-8",
            statusCode: StatusCodes.Status400BadRequest);
    }

    ApplicationUser? user;
    if (identifier.Contains('@', StringComparison.Ordinal))
    {
        var normalizedEmail = userManager.NormalizeEmail(identifier);
        user = await db.Users
            .Where(u => u.NormalizedEmail == normalizedEmail)
            .OrderByDescending(u => u.CreatedAtUtc)
            .FirstOrDefaultAsync();
    }
    else
    {
        var normalizedPhone = PhoneNormalizer.Normalize(identifier);
        user = await userManager.FindByNameAsync(normalizedPhone);
    }

    if (user is null)
    {
        var fresh = antiforgery.GetAndStoreTokens(ctx);
        return Results.Content(
            LoginPages.RenderLogin(
                fresh.FormFieldName,
                fresh.RequestToken ?? string.Empty,
                "Kullanıcı adı veya şifre hatalı.",
                identifier),
            "text/html; charset=utf-8",
            statusCode: StatusCodes.Status401Unauthorized);
    }

    if (await userManager.IsLockedOutAsync(user))
    {
        var fresh = antiforgery.GetAndStoreTokens(ctx);
        return Results.Content(
            LoginPages.RenderLogin(
                fresh.FormFieldName,
                fresh.RequestToken ?? string.Empty,
                "Çok fazla hatalı deneme nedeniyle hesabınız geçici olarak kilitlendi.",
                identifier),
            "text/html; charset=utf-8",
            statusCode: StatusCodes.Status423Locked);
    }

    if (!await userManager.CheckPasswordAsync(user, password))
    {
        await userManager.AccessFailedAsync(user);
        var fresh = antiforgery.GetAndStoreTokens(ctx);
        return Results.Content(
            LoginPages.RenderLogin(
                fresh.FormFieldName,
                fresh.RequestToken ?? string.Empty,
                "Kullanıcı adı veya şifre hatalı.",
                identifier),
            "text/html; charset=utf-8",
            statusCode: StatusCodes.Status401Unauthorized);
    }

    await userManager.ResetAccessFailedCountAsync(user);

    var isAdmin = await userManager.IsInRoleAsync(user, RoleNames.Admin);
    if (!isAdmin)
    {
        var fresh = antiforgery.GetAndStoreTokens(ctx);
        return Results.Content(
            LoginPages.RenderLogin(
                fresh.FormFieldName,
                fresh.RequestToken ?? string.Empty,
                "Bu panele yalnızca Admin rolüne sahip kullanıcılar giriş yapabilir.",
                identifier),
            "text/html; charset=utf-8",
            statusCode: StatusCodes.Status403Forbidden);
    }

    var roles = await userManager.GetRolesAsync(user);
    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id),
        new(ClaimTypes.Name, $"{user.Name} {user.Surname}".Trim()),
        new(ClaimTypes.Email, user.Email ?? string.Empty)
    };
    foreach (var role in roles)
    {
        claims.Add(new Claim(ClaimTypes.Role, role));
    }

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);

    await ctx.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        principal,
        new AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(12)
        });

    return Results.Redirect("/hangfire");
});

app.MapGet("/logout", async (HttpContext ctx) =>
{
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
});

app.MapPost("/logout", async (HttpContext ctx) =>
{
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
});

app.MapGet("/access-denied", () => Results.Content(
    LoginPages.RenderAccessDenied(),
    "text/html; charset=utf-8",
    statusCode: StatusCodes.Status403Forbidden));

// Register daily recurring job (03:00 Turkey time)
var turkeyTimeZone = ResolveTurkeyTimeZone();
var recurringJobManager = app.Services.GetRequiredService<IRecurringJobManager>();
recurringJobManager.AddOrUpdate<PremiumRoleExpirationJob>(
    "premium-role-expiration",
    job => job.ExecuteAsync(CancellationToken.None),
    Cron.Daily(3, 0),
    new RecurringJobOptions
    {
        TimeZone = turkeyTimeZone
    });

recurringJobManager.AddOrUpdate<PendingMatchReminderJob>(
    "pending-match-3day-sms-reminder",
    job => job.ExecuteAsync(CancellationToken.None),
    Cron.Daily(10, 0),
    new RecurringJobOptions
    {
        TimeZone = turkeyTimeZone
    });

app.Logger.LogInformation(
    "Hangfire servisi başlatılıyor. Şema={Schema}, ZamanDilimi={TimeZone}, RecurringJobs=[premium-role-expiration (03:00), pending-match-3day-sms-reminder (10:00)]",
    hangfireSchema,
    turkeyTimeZone.Id);

app.Run();

static TimeZoneInfo ResolveTurkeyTimeZone()
{
    foreach (var id in new[] { "Europe/Istanbul", "Turkey Standard Time" })
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
        }
        catch (InvalidTimeZoneException)
        {
        }
    }

    return TimeZoneInfo.CreateCustomTimeZone("TRT", TimeSpan.FromHours(3), "Turkey Time", "Turkey Time");
}
