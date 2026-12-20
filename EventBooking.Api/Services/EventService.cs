using EventBooking.Api.Contracts;
using EventBooking.Api.Data;
using EventBooking.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EventBooking.Api.Services;

public sealed record UpdateResult(Event Event, bool Changed);

public sealed class EventService(BookingDbContext db)
{
    public async Task<UpdateResult> UpdateAsync(Guid id, Guid organizerId, UpdateEventRequest input, CancellationToken ct)
    {
        var current = await db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, ct)
            ?? throw new ApiException(404, "NOT_FOUND", "Event not found.");
        if (current.OrganizerId != organizerId) throw new ApiException(403, "FORBIDDEN", "You do not own this event.");
        if (current.Version != input.Version) throw new ApiException(409, "VERSION_CONFLICT", "Reload the event and retry.");
        var title = input.Title?.Trim() ?? current.Title;
        var description = input.Description?.Trim() ?? current.Description;
        var venue = input.Venue?.Trim() ?? current.Venue;
        var start = input.StartsAt?.ToUniversalTime() ?? current.StartsAt;
        var capacity = input.Capacity ?? current.Capacity;
        var status = input.Status is null ? current.Status : input.Status.Trim().ToLowerInvariant() switch
        {
            "open" => EventStatus.Open,
            "cancelled" => EventStatus.Cancelled,
            _ => throw new ApiException(400, "VALIDATION", "Status must be Open or Cancelled.")
        };
        if (current.Status == EventStatus.Cancelled && status != EventStatus.Cancelled)
            throw new ApiException(400, "VALIDATION", "Cancelled events cannot be reopened.");
        if (title.Length == 0 || venue.Length == 0 || input.StartsAt is not null && start <= DateTimeOffset.UtcNow)
            throw new ApiException(400, "VALIDATION", "Title and venue are required; a changed date must be in the future.");
        if (capacity < current.Sold)
            throw new ApiException(409, "CAPACITY_CONFLICT", "Capacity cannot be less than sold tickets.");
        if (title == current.Title && description == current.Description && venue == current.Venue &&
            start == current.StartsAt && capacity == current.Capacity && status == current.Status)
            return new UpdateResult(current, false);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var count = await db.Events.Where(e => e.Id == id && e.OrganizerId == organizerId &&
            e.Version == input.Version && e.Sold <= capacity).ExecuteUpdateAsync(set => set
            .SetProperty(e => e.Title, title)
            .SetProperty(e => e.Description, description)
            .SetProperty(e => e.Venue, venue)
            .SetProperty(e => e.StartsAt, start)
            .SetProperty(e => e.Capacity, capacity)
            .SetProperty(e => e.Status, status)
            .SetProperty(e => e.Version, e => e.Version + 1)
            .SetProperty(e => e.UpdatedAt, now), ct);
        if (count == 0)
            throw new ApiException(409, "VERSION_OR_CAPACITY_CONFLICT", "Event changed; reload before retrying.");
        var updated = await db.Events.AsNoTracking().SingleAsync(e => e.Id == id, ct);

        // One notification per distinct booked customer, not one per purchase.
        // Every booking locks the event row before inserting; this edit holds that same lock until commit.
        var recipients = await (from b in db.Bookings
                                join u in db.Users on b.CustomerId equals u.Id
                                where b.EventId == id
                                select new { u.Id, u.Email }).Distinct().ToListAsync(ct);
        db.EmailJobs.AddRange(recipients.Select(u => EmailJobs.Updated(updated, u.Id, u.Email)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new UpdateResult(updated, true);
    }
}
