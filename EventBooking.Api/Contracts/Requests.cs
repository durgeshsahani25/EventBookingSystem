using System.ComponentModel.DataAnnotations;

namespace EventBooking.Api.Contracts;

public sealed record RegisterRequest(
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 10)] string Password,
    [Required, StringLength(20)] string Role,
    string? RegistrationCode,
    string? OrganizerCode);

public sealed record LoginRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(128, MinimumLength = 10)] string Password);

public sealed record CreateEventRequest(
    [Required, StringLength(120)] string Title,
    [StringLength(2000)] string? Description,
    [Required, StringLength(200)] string Venue,
    DateTimeOffset StartsAt,
    [Range(1, 1_000_000)] int Capacity,
    bool Benchmark = false);

public sealed record UpdateEventRequest(
    [Range(1, long.MaxValue)] long Version,
    [StringLength(120, MinimumLength = 1)] string? Title,
    [StringLength(2000)] string? Description,
    [StringLength(200, MinimumLength = 1)] string? Venue,
    DateTimeOffset? StartsAt,
    [Range(1, 1_000_000)] int? Capacity,
    [StringLength(20)] string? Status);

public sealed record CreateBookingRequest(Guid EventId, [Range(1, 10)] int Quantity);
