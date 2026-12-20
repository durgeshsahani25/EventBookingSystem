using EventBooking.Api.Contracts;
using EventBooking.Api.Data;
using EventBooking.Api.Models;
using EventBooking.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EventBooking.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/jobs")]
public sealed class JobsController(BookingDbContext db, EmailSettings settings) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int limit = 50, [FromQuery] int offset = 0, CancellationToken ct = default)
    {
        Pagination.Validate(limit, offset);
        var id = User.Id();
        var query = db.EmailJobs.AsNoTracking();
        query = User.IsInRole(Roles.Organizer)
            ? query.Where(j => db.Events.Any(e => e.Id == j.EventId && e.OrganizerId == id))
            : query.Where(j => j.CustomerId == id);
        var jobs = await query.OrderByDescending(j => j.CreatedAt).ThenBy(j => j.Id)
            .Skip(offset).Take(limit)
            .Select(j => new JobResponse(j.Id, j.EventId, j.BookingId, j.Type, j.State, j.Attempts,
                j.CreatedAt, j.SentAt, j.ProviderMessageId, j.LastError)).ToListAsync(ct);
        return Ok(new { configured = settings.Configured, jobs, limit, offset });
    }
}
