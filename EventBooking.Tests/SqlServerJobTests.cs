using EventBooking.Api.Data;
using EventBooking.Api.Models;
using EventBooking.Api.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EventBooking.Tests;

// The test creates only a uniquely named disposable database on a local test instance.
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QUEUE_TEST_CONNECTION")))
            Skip = "Set QUEUE_TEST_CONNECTION for the optional SQL Server integration test.";
    }
}

public sealed class SqlServerJobTests
{
    [SqlServerFact]
    public async Task QueueRetriesAndAtomicClaimPermitOnlyOneSuccessfulSend()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("QUEUE_TEST_CONNECTION")!)
        {
            InitialCatalog = "EventBookingQueueTest_" + Guid.NewGuid().ToString("N")
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<BookingDbContext>().UseSqlServer(connection).Options;
        await using var db = new BookingDbContext(options);
        await db.Database.MigrateAsync();
        try
        {
            var organizer = new AppUser { Email = "organizer@example.invalid", Name = "Organizer", Role = Roles.Organizer };
            var customer = new AppUser { Email = "customer@example.invalid", Name = "Customer" };
            var e = new Event { OrganizerId = organizer.Id, Title = "Test", Venue = "Mumbai", Capacity = 10, StartsAt = DateTimeOffset.UtcNow.AddDays(1) };
            var booking = new Booking { EventId = e.Id, CustomerId = customer.Id, Quantity = 1, RequestKey = "unit-test" };
            var job = EmailJobs.Confirmation(booking, e, customer.Email);
            db.Users.AddRange(organizer, customer);
            db.Events.Add(e);
            db.Bookings.Add(booking);
            db.EmailJobs.Add(job);
            await db.SaveChangesAsync();

            var sender = new RetrySender();
            var processor = new EmailJobProcessor(db, sender, NullLogger<EmailJobProcessor>.Instance);
            Assert.True(await processor.ProcessOneAsync(CancellationToken.None));
            var failed = await db.EmailJobs.AsNoTracking().SingleAsync(x => x.Id == job.Id);
            Assert.Equal(JobStatus.Pending, failed.State);
            Assert.Equal(1, failed.Attempts);
            Assert.True(failed.AvailableAt > DateTimeOffset.UtcNow);
            await db.EmailJobs.Where(x => x.Id == job.Id).ExecuteUpdateAsync(set => set.SetProperty(x => x.AvailableAt, DateTimeOffset.UtcNow.AddSeconds(-1)));

            await using var db2 = new BookingDbContext(options);
            await using var db3 = new BookingDbContext(options);
            var p2 = new EmailJobProcessor(db2, sender, NullLogger<EmailJobProcessor>.Instance);
            var p3 = new EmailJobProcessor(db3, sender, NullLogger<EmailJobProcessor>.Instance);
            await Task.WhenAll(p2.ProcessOneAsync(CancellationToken.None), p3.ProcessOneAsync(CancellationToken.None));
            var sent = await db.EmailJobs.AsNoTracking().SingleAsync(x => x.Id == job.Id);
            Assert.Equal(JobStatus.Sent, sent.State);
            Assert.Equal(2, sent.Attempts);
            Assert.Equal("mock-accepted", sent.ProviderMessageId);
            Assert.Equal(2, sender.Calls);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class RetrySender : IEmailSender
    {
        private int calls;
        public int Calls => calls;
        public Task<string> SendAsync(EmailJob job, CancellationToken ct)
        {
            if (Interlocked.Increment(ref calls) == 1) throw new HttpRequestException("Mock provider HTTP 429.");
            return Task.FromResult("mock-accepted");
        }
    }
}
