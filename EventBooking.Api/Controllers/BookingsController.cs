using EventBooking.Api.Contracts;
using EventBooking.Api.Data;
using EventBooking.Api.Models;
using EventBooking.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EventBooking.Api.Controllers;

[ApiController]
[Authorize(Roles = Roles.Customer)]
[Route("api/bookings")]
public sealed class BookingsController(BookingDbContext db, BookingService service) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Book(CreateBookingRequest request, CancellationToken ct)
    {
        var key = Request.Headers["Idempotency-Key"].ToString().Trim();
        if (string.IsNullOrEmpty(key) || key.Length > 128 || request.EventId == Guid.Empty)
            throw new ApiException(400, "VALIDATION", "Event ID and Idempotency-Key (1-128 characters) required.");

        var baseline = Request.Headers["X-Booking-Mode"].ToString().Equals("baseline", StringComparison.OrdinalIgnoreCase);
        var result = await service.BookAsync(User.Id(), User.Email(), request, key, baseline, ct);
        return StatusCode(result.Replayed ? 200 : 201, new { booking = BookingResponse.From(result.Booking), replayed = result.Replayed });
    }

    [HttpGet]
    public async Task<IActionResult> Mine([FromQuery] int limit = 50, [FromQuery] int offset = 0, CancellationToken ct = default)
    {
        Pagination.Validate(limit, offset);
        var id = User.Id();
        var list = await db.Bookings.AsNoTracking().Where(x => x.CustomerId == id)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        return Ok(new { bookings = list.Select(BookingResponse.From), limit, offset });
    }
}
