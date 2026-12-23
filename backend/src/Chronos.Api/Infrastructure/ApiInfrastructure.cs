using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Chronos.Domain;
using Chronos.Infrastructure.Data;
using Chronos.Infrastructure.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace Chronos.Api.Infrastructure;

/// <summary>Reads the signed-in user from the JWT claims; "system" outside a request (startup tasks).</summary>
public class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;
    public string Username => Principal?.Identity?.Name ?? "system";
    public string Role => Principal?.FindFirstValue(ClaimTypes.Role) ?? Roles.Admin;
    public int? FacultyId => int.TryParse(Principal?.FindFirstValue("facultyId"), out var v) ? v : null;
    public int? SectionId => int.TryParse(Principal?.FindFirstValue("sectionId"), out var v) ? v : null;
}

public class TokenService(IConfiguration config)
{
    public (string Token, DateTime Expires) Create(User user)
    {
        var jwt = config.GetSection("Jwt");
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role),
            new("displayName", user.DisplayName),
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString())
        };
        if (user.FacultyId is int f) claims.Add(new Claim("facultyId", f.ToString()));
        if (user.SectionId is int s) claims.Add(new Claim("sectionId", s.ToString()));

        var expires = DateTime.UtcNow.AddHours(double.Parse(jwt["ExpiryHours"] ?? "8"));
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!));
        var token = new JwtSecurityToken(jwt["Issuer"], jwt["Audience"], claims, expires: expires,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

/// <summary>Maps application errors to RFC 7807 problem responses with a readable message.</summary>
public class AppExceptionHandler(ILogger<AppExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, title, details) = exception switch
        {
            AppException app => (app.StatusCode, app.Message, app.Details),
            DbUpdateException => (409, "This change conflicts with existing data. The record may be in use by an offering, timetable or disruption.", (object?)null),
            _ => (500, "An unexpected error occurred.", null)
        };
        if (status == 500) logger.LogError(exception, "Unhandled error");

        var problem = new ProblemDetails { Status = status, Title = title };
        if (details is not null) problem.Extensions["details"] = details;
        http.Response.StatusCode = status;
        await http.Response.WriteAsJsonAsync(problem, ct);
        return true;
    }
}

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ChronosDbContext>();
        await db.Database.EnsureCreatedAsync();
        await DataSeeder.SeedAsync(db);

        if (config.GetValue("Seed:GenerateInitialTimetable", true) && !await db.Timetables.AnyAsync())
        {
            var timetables = scope.ServiceProvider.GetRequiredService<TimetableService>();
            var generated = await timetables.GenerateAsync("Fall 2026 – Final exam timetable", config.GetValue("Solver:TimeLimitSeconds", 15.0), workers: 1);
            // One worker + fixed seed: the demo always starts from the same exam timetable.
            if (generated.Timetable is not null)
            {
                await timetables.PublishAsync(generated.Timetable.Id);
                logger.LogInformation("Initial timetable generated and published ({Status}, {Ms} ms).", generated.Status, generated.SolveMilliseconds);
            }
            else
            {
                logger.LogWarning("Initial timetable could not be generated: {Messages}", string.Join(" ", generated.Messages));
            }
        }
    }
}
