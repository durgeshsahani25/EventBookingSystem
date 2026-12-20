using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using EventBooking.Api.Contracts;
using EventBooking.Api.Models;
using Microsoft.IdentityModel.Tokens;

namespace EventBooking.Api.Services;

public sealed class JwtSettings
{
    public string Key { get; set; } = "";
    public string Issuer { get; set; } = "EventBooking";
    public string Audience { get; set; } = "EventBookingClients";
    public int ExpirationMinutes { get; set; } = 120;
}

public sealed class AuthService(JwtSettings settings)
{
    public AuthResponse IssueToken(AppUser user)
    {
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(settings.ExpirationMinutes);
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Key)), SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        var token = new JwtSecurityToken(settings.Issuer, settings.Audience, claims,
            notBefore: now.UtcDateTime, expires: expires.UtcDateTime, signingCredentials: credentials);
        return new AuthResponse(UserResponse.From(user), new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public static bool CodeMatches(string? submitted, string? expected)
    {
        if (string.IsNullOrEmpty(expected) || submitted is null) return false;
        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(submitted)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }
}
