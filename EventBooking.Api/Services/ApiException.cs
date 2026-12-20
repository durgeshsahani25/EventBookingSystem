using System.Security.Claims;

namespace EventBooking.Api.Services;

public sealed class ApiException(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

public static class RequestIdentity
{
    public static Guid Id(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id : throw new ApiException(401, "UNAUTHORIZED", "Invalid user identity.");

    public static string Email(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.Email) ?? throw new ApiException(401, "UNAUTHORIZED", "Invalid user identity.");
}

public static class Pagination
{
    public static void Validate(int limit, int offset)
    {
        if (limit is < 1 or > 100 || offset is < 0 or > 1_000_000)
            throw new ApiException(400, "VALIDATION", "limit must be 1-100 and offset 0-1000000.");
    }
}
