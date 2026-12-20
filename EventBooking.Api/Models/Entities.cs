namespace EventBooking.Api.Models;

public static class Roles
{
    public const string Organizer = "Organizer";
    public const string Customer = "Customer";
}

public static class EventStatus
{
    public const string Open = "Open";
    public const string Cancelled = "Cancelled";
}

public static class JobStatus
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Sent = "Sent";
    public const string Dead = "Dead";
    public const string Suppressed = "Suppressed";
}

public static class JobType
{
    public const string BookingConfirmation = "BookingConfirmation";
    public const string EventUpdate = "EventUpdate";
}

public sealed class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = Roles.Customer;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Event
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizerId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Venue { get; set; } = "";
    public DateTimeOffset StartsAt { get; set; }
    public int Capacity { get; set; }
    public int Sold { get; set; }
    public string Status { get; set; } = EventStatus.Open;
    public long Version { get; set; } = 1;
    public long InventoryVersion { get; set; }
    public bool Benchmark { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Booking
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EventId { get; set; }
    public Guid CustomerId { get; set; }
    public int Quantity { get; set; }
    public string RequestKey { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class EmailJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EventId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? BookingId { get; set; }
    public string Type { get; set; } = "";
    public string Recipient { get; set; } = "";
    public string Subject { get; set; } = "";
    public string TextBody { get; set; } = "";
    public string DedupeKey { get; set; } = "";
    public string State { get; set; } = JobStatus.Pending;
    public int Attempts { get; set; }
    public DateTimeOffset AvailableAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LeaseUntil { get; set; }
    public Guid? LeaseToken { get; set; }
    public string? ProviderMessageId { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
}
