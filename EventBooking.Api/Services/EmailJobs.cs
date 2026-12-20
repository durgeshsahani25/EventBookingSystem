using EventBooking.Api.Models;

namespace EventBooking.Api.Services;

public static class EmailJobs
{
    public static EmailJob Confirmation(Booking booking, Event e, string email) => new()
    {
        EventId = e.Id,
        CustomerId = booking.CustomerId,
        BookingId = booking.Id,
        Recipient = email,
        Type = JobType.BookingConfirmation,
        DedupeKey = $"booking:{booking.Id:N}",
        State = e.Benchmark ? JobStatus.Suppressed : JobStatus.Pending,
        Subject = $"Booking confirmed: {e.Title}",
        TextBody = $"Your booking is confirmed.\n\nEvent: {e.Title}\nVenue: {e.Venue}\n" +
                   $"Starts (UTC): {e.StartsAt:O}\nTickets: {booking.Quantity}\nBooking ID: {booking.Id}"
    };

    public static EmailJob Updated(Event e, Guid customerId, string email) => new()
    {
        EventId = e.Id,
        CustomerId = customerId,
        Recipient = email,
        Type = JobType.EventUpdate,
        DedupeKey = $"event:{e.Id:N}:{e.Version}:{customerId:N}",
        State = e.Benchmark ? JobStatus.Suppressed : JobStatus.Pending,
        Subject = e.Status == EventStatus.Cancelled ? $"Event cancelled: {e.Title}" : $"Event updated: {e.Title}",
        TextBody = $"An event you booked has changed.\n\nEvent: {e.Title}\nVenue: {e.Venue}\n" +
                   $"Starts (UTC): {e.StartsAt:O}\nStatus: {e.Status}\nDescription: {e.Description}\nVersion: {e.Version}"
    };
}
