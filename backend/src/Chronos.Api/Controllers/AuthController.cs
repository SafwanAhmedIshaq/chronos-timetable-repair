using Chronos.Api.Contracts;
using Chronos.Api.Infrastructure;
using Chronos.Domain;
using Chronos.Infrastructure.Data;
using Chronos.Infrastructure.Security;
using Chronos.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(ChronosDbContext db, TokenService tokens, ICurrentUser current) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == request.Username.Trim().ToLower());
        if (user is null || !PasswordHasher.Verify(request.Password, user.PasswordHash))
            return Unauthorized(new ProblemDetails { Status = 401, Title = "Incorrect username or password." });
        var (token, expires) = tokens.Create(user);
        return new LoginResponse(token, expires, UserDto.From(user));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserDto>> Me()
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Username == current.Username);
        return user is null ? NotFound() : UserDto.From(user);
    }
}

[ApiController]
[Route("api/users")]
[Authorize(Roles = Roles.Admin)]
public class UsersController(ChronosDbContext db, AuditService audit) : ControllerBase
{
    [HttpGet]
    public async Task<IEnumerable<UserDto>> List() =>
        (await db.Users.AsNoTracking().OrderBy(u => u.Role).ThenBy(u => u.Username).ToListAsync()).Select(UserDto.From);

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create(CreateUserRequest request)
    {
        if (!Roles.All.Contains(request.Role)) throw new AppException($"Role must be one of: {string.Join(", ", Roles.All)}.");
        if (request.Role == Roles.Faculty && (request.FacultyId is null || !await db.Faculty.AnyAsync(f => f.Id == request.FacultyId)))
            throw new AppException("A faculty account must be linked to an existing faculty member.");
        if (request.Role == Roles.Student && (request.SectionId is null || !await db.Sections.AnyAsync(s => s.Id == request.SectionId)))
            throw new AppException("A student account must be linked to an existing section.");
        var username = request.Username.Trim().ToLower();
        if (await db.Users.AnyAsync(u => u.Username == username)) throw AppException.Conflict("That username is taken.");

        var user = new User
        {
            Username = username,
            DisplayName = request.DisplayName.Trim(),
            Role = request.Role,
            PasswordHash = PasswordHasher.Hash(request.Password),
            FacultyId = request.Role == Roles.Faculty ? request.FacultyId : null,
            SectionId = request.Role == Roles.Student ? request.SectionId : null
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        audit.Record("Create", nameof(User), user.Id, $"{user.Username} ({user.Role})");
        await db.SaveChangesAsync();
        return UserDto.From(user);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var user = await db.Users.FindAsync(id) ?? throw AppException.NotFound("User");
        if (user.Username == "admin") throw AppException.Conflict("The built-in administrator cannot be deleted.");
        db.Users.Remove(user);
        audit.Record("Delete", nameof(User), id, user.Username);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
