using EventBooking.Api.Contracts;
using EventBooking.Api.Data;
using EventBooking.Api.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EventBooking.Api.Services;

public sealed record BookingResult(Booking Booking, bool Replayed);

public sealed class BookingService(BookingDbContext db)
{
    public async Task<BookingResult> BookAsync(Guid customerId, string email, CreateBookingRequest request,
        string key, bool baseline, CancellationToken ct)
    {
        // A retry must return the original booking even when the event is now sold out.
        var prior = await FindExisting(customerId, key, request, ct);
        if (prior is not null) return new BookingResult(prior, true);

        long? observedVersion = null;
        if (baseline)
        {
            // Initial implementation reads a snapshot before attempting its conditional write.
            var snapshot = await db.Events.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.EventId, ct)
                ?? throw new ApiException(404, "NOT_FOUND", "Event not found.");
            if (!snapshot.Benchmark)
                throw new ApiException(403, "BASELINE_RESTRICTED", "Baseline is available only for benchmark events.");
            observedVersion = snapshot.InventoryVersion;
        }

        Booking? result;
        try
        {
            result = await ReserveAsync(customerId, email, request, key, observedVersion, ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && sql.Number is 2601 or 2627)
        {
            // A concurrent request used the same idempotency key. Its failed write rolled back the seat reservation.
            db.ChangeTracker.Clear();
            var existing = await FindExisting(customerId, key, request, ct);
            if (existing is not null) return new BookingResult(existing, true);
            throw;
        }
        if (result is not null) return new BookingResult(result, false);

        prior = await FindExisting(customerId, key, request, ct);
        if (prior is not null) return new BookingResult(prior, true);
        var current = await db.Events.AsNoTracking().SingleOrDefaultAsync(x => x.Id == request.EventId, ct)
            ?? throw new ApiException(404, "NOT_FOUND", "Event not found.");
        if (current.Status != EventStatus.Open || current.StartsAt <= DateTimeOffset.UtcNow ||
            current.Capacity - current.Sold < request.Quantity)
            throw new ApiException(409, "TICKETS_UNAVAILABLE", "Event unavailable or not enough tickets.");
        throw new ApiException(409, "BOOKING_CONTENTION", "Inventory changed concurrently; retry with the same key.");
    }

    private async Task<Booking?> ReserveAsync(Guid customerId, string email, CreateBookingRequest request,
        string key, long? observedVersion, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var query = db.Events.Where(e => e.Id == request.EventId && e.Status == EventStatus.Open &&
            e.StartsAt > now && e.Capacity - e.Sold >= request.Quantity);

        if (observedVersion.HasValue)
            query = query.Where(e => e.InventoryVersion == observedVersion.Value && e.Benchmark);

        // SQL Server acquires the event row's update lock, checks the current capacity, and increments atomically.
        // The optimized path does not require an earlier inventory revision to match.
        var affected = await query.ExecuteUpdateAsync(set => set
            .SetProperty(e => e.Sold, e => e.Sold + request.Quantity)
            .SetProperty(e => e.InventoryVersion, e => e.InventoryVersion + 1), ct);

        if (affected == 0)
        {
            await transaction.RollbackAsync(ct);
            return null;
        }

        var e = await db.Events.AsNoTracking().SingleAsync(x => x.Id == request.EventId, ct);
        var booking = new Booking
        {
            EventId = request.EventId, CustomerId = customerId, Quantity = request.Quantity,
            RequestKey = key, CreatedAt = now
        };
        db.Bookings.Add(booking);
        db.EmailJobs.Add(EmailJobs.Confirmation(booking, e, email));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return booking;
    }

    private async Task<Booking?> FindExisting(Guid customerId, string key, CreateBookingRequest request, CancellationToken ct)
    {
        var booking = await db.Bookings.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CustomerId == customerId && x.RequestKey == key, ct);
        if (booking is not null && (booking.EventId != request.EventId || booking.Quantity != request.Quantity))
            throw new ApiException(409, "IDEMPOTENCY_CONFLICT", "This key was used for different booking details.");
        return booking;
    }
}
