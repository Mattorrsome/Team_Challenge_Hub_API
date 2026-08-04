using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TeamChallengeHub.Api.Data;
using TeamChallengeHub.Api.Data.Entities;
using TeamChallengeHub.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddScoped<IAiDraftService, MockAiDraftService>();
builder.Services.AddScoped<IChallengeService, ChallengeService>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "tch_session";
        options.Cookie.HttpOnly = true;
        // Lax works because the Angular dev server proxies /api, making the
        // cookie first-party. A cross-site deploy topology needs
        // SameSite=None + Secure (and an HTTPS frontend) — but there's no
        // antiforgery token in this app, so SameSite=Lax IS the CSRF defence
        // today. Don't switch to None without adding antiforgery tokens.
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;

        // This is an API, not an MVC app: answer with status codes instead of
        // redirecting to a login page that doesn't exist.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };

        // Revalidate against the DB on every authenticated request: without
        // this, a demoted or deleted user's cookie keeps working (with the
        // stale role, or a dead id that later trips the Challenges FK) for up
        // to 7 sliding days. One small query per request is worth it at this
        // scale for sessions to stop working immediately on demotion/deletion.
        options.Events.OnValidatePrincipal = async context =>
        {
            var idClaim = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idClaim, out var id))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var role = await db.Users.Where(u => u.Id == id)
                .Select(u => u.Role.ToString()).FirstOrDefaultAsync();

            if (role is null)
            {
                // The user no longer exists: nothing to fall back to.
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }

            if (role != context.Principal!.FindFirstValue(ClaimTypes.Role))
            {
                // Role changed since the cookie was issued (e.g. a demotion):
                // refresh the ticket with the current role instead of forcing
                // a full sign-out, so role authorization on this very request
                // (and the reissued cookie) reflects reality immediately.
                var claims = context.Principal!.Claims
                    .Where(c => c.Type != ClaimTypes.Role)
                    .Append(new Claim(ClaimTypes.Role, role));
                var identity = new ClaimsIdentity(claims, context.Scheme.Name);
                context.ReplacePrincipal(new ClaimsPrincipal(identity));
                context.ShouldRenew = true;
            }
        };
    });

builder.Services.AddAuthorization();

var allowedOrigin = builder.Configuration["AllowedOrigin"] ?? "http://localhost:4200";
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
        policy.WithOrigins(allowedOrigin)
            .AllowAnyHeader()
            .AllowAnyMethod()
            // Required for the session cookie on cross-origin requests. An
            // origin wildcard is incompatible with this, hence WithOrigins.
            .AllowCredentials());
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    DbSeeder.EnsureSeededPasswords(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>());
}

app.UseHttpsRedirection();
app.UseCors("AllowFrontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program { }
