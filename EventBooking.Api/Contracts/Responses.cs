using EventBooking.Api.Models;

namespace EventBooking.Api.Contracts;

public sealed record UserResponse(Guid Id, string Name, string Email, string Role)
{
    public static UserResponse From(AppUser user) => new(user.Id, user.Name, user.Email, user.Role);
}
public sealed record AuthResponse(UserResponse User, string AccessToken, DateTimeOffset ExpiresAt);
public sealed record EventResponse(Guid Id, Guid OrganizerId, string Title, string Description, string Venue,
    DateTimeOffset StartsAt, int Capacity, int Sold, int Remaining, string Status, long Version, bool Benchmark)
{
    public static EventResponse From(Event e) => new(e.Id, e.OrganizerId, e.Title, e.Description, e.Venue,
        e.StartsAt, e.Capacity, e.Sold, e.Capacity - e.Sold, e.Status, e.Version, e.Benchmark);
}
public sealed record BookingResponse(Guid Id, Guid EventId, Guid CustomerId, int Quantity, DateTimeOffset CreatedAt)
{
    public static BookingResponse From(Booking b) => new(b.Id, b.EventId, b.CustomerId, b.Quantity, b.CreatedAt);
}
public sealed record JobResponse(Guid Id, Guid EventId, Guid? BookingId, string Type, string State, int Attempts,
    DateTimeOffset CreatedAt, DateTimeOffset? SentAt, string? ProviderMessageId, string? LastError);
