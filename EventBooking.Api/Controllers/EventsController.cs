using EventBooking.Api.Contracts;
using EventBooking.Api.Data;
using EventBooking.Api.Models;
using EventBooking.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EventBooking.Api.Controllers;

[ApiController]
[Route("api/events")]
public sealed class EventsController(BookingDbContext db, EventService events) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int limit = 50, [FromQuery] int offset = 0, CancellationToken ct = default)
    {
        Pagination.Validate(limit, offset);
        var now = DateTimeOffset.UtcNow;
        var list = await db.Events.AsNoTracking().Where(x => !x.Benchmark && x.Status == EventStatus.Open && x.StartsAt > now)
            .OrderBy(x => x.StartsAt).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        return Ok(new { events = list.Select(EventResponse.From), limit, offset });
    }

    [Authorize(Roles = Roles.Organizer)]
    [HttpGet("mine")]
    public async Task<IActionResult> Mine([FromQuery] int limit = 50, [FromQuery] int offset = 0, CancellationToken ct = default)
    {
        Pagination.Validate(limit, offset);
        var userId = User.Id();
        var list = await db.Events.AsNoTracking().Where(x => x.OrganizerId == userId)
            .OrderBy(x => x.StartsAt).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        return Ok(new { events = list.Select(EventResponse.From), limit, offset });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var e = await db.Events.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new ApiException(404, "NOT_FOUND", "Event not found.");
        return Ok(new { @event = EventResponse.From(e) });
    }

    [Authorize(Roles = Roles.Organizer)]
    [HttpPost]
    public async Task<IActionResult> Create(CreateEventRequest request, CancellationToken ct)
    {
        if (request.StartsAt <= DateTimeOffset.UtcNow || string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Venue))
            throw new ApiException(400, "VALIDATION", "Title, venue and a future start time are required.");
        var e = new Event
        {
            OrganizerId = User.Id(), Title = request.Title.Trim(), Description = request.Description?.Trim() ?? "",
            Venue = request.Venue.Trim(), StartsAt = request.StartsAt.ToUniversalTime(), Capacity = request.Capacity,
            Benchmark = request.Benchmark
        };
        db.Events.Add(e);
        await db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = e.Id }, new { @event = EventResponse.From(e) });
    }

    [Authorize(Roles = Roles.Organizer)]
    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateEventRequest input, CancellationToken ct)
    {
        var result = await events.UpdateAsync(id, User.Id(), input, ct);
        return Ok(new { @event = EventResponse.From(result.Event), changed = result.Changed });
    }

    [Authorize(Roles = Roles.Organizer)]
    [HttpGet("{id:guid}/bookings")]
    public async Task<IActionResult> Bookings(Guid id, [FromQuery] int limit = 50, [FromQuery] int offset = 0, CancellationToken ct = default)
    {
        Pagination.Validate(limit, offset);
        var owner = await db.Events.AsNoTracking().Where(e => e.Id == id).Select(e => (Guid?)e.OrganizerId).SingleOrDefaultAsync(ct);
        if (owner is null) throw new ApiException(404, "NOT_FOUND", "Event not found.");
        if (owner != User.Id()) throw new ApiException(403, "FORBIDDEN", "You do not own this event.");
        var result = await db.Bookings.AsNoTracking().Where(b => b.EventId == id).OrderByDescending(b => b.CreatedAt)
            .ThenBy(b => b.Id).Skip(offset).Take(limit).ToListAsync(ct);
        return Ok(new { bookings = result.Select(BookingResponse.From), limit, offset });
    }
}
