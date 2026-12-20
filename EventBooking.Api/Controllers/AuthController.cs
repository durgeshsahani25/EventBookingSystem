using EventBooking.Api.Contracts;
using EventBooking.Api.Data;
using EventBooking.Api.Models;
using EventBooking.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EventBooking.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(BookingDbContext db, IPasswordHasher<AppUser> hasher,
    AuthService auth, IConfiguration config) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct)
    {
        var registrationCode = config["Registration:Code"];
        if (!AuthService.CodeMatches(request.RegistrationCode, registrationCode))
            throw new ApiException(403, "REGISTRATION_RESTRICTED", "Valid registration code required.");
        var role = request.Role.Trim().ToLowerInvariant() switch
        {
            "organizer" => Roles.Organizer,
            "customer" => Roles.Customer,
            _ => throw new ApiException(400, "VALIDATION", "Role must be Organizer or Customer.")
        };
        if (role == Roles.Organizer && !AuthService.CodeMatches(request.OrganizerCode, config["Registration:OrganizerCode"]))
            throw new ApiException(403, "ORGANIZER_RESTRICTED", "Organizer invitation code required.");

        var user = new AppUser
        {
            Name = request.Name.Trim(),
            Email = request.Email.Trim().ToLowerInvariant(),
            Role = role
        };
        if (string.IsNullOrWhiteSpace(user.Name)) throw new ApiException(400, "VALIDATION", "Name is required.");
        user.PasswordHash = hasher.HashPassword(user, request.Password);
        db.Users.Add(user);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && sql.Number is 2601 or 2627)
        {
            throw new ApiException(409, "EMAIL_EXISTS", "Email is already registered.");
        }
        return StatusCode(201, auth.IssueToken(user));
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email, ct);
        if (user is null) throw new ApiException(401, "INVALID_CREDENTIALS", "Invalid email or password.");
        var check = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (check == PasswordVerificationResult.Failed) throw new ApiException(401, "INVALID_CREDENTIALS", "Invalid email or password.");
        if (check == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, request.Password);
            await db.SaveChangesAsync(ct);
        }
        return Ok(auth.IssueToken(user));
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<UserResponse>> Me(CancellationToken ct)
    {
        var id = User.Id();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (user is null) throw new ApiException(404, "NOT_FOUND", "User not found.");
        return Ok(UserResponse.From(user));
    }
}
