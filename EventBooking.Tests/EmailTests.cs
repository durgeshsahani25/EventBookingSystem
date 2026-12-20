using System.Net;
using System.Text.Json;
using EventBooking.Api.Models;
using EventBooking.Api.Services;
using Xunit;

namespace EventBooking.Tests;

public class EmailTests
{
    [Fact]
    public void ConfirmationSnapshotIncludesBookingDetails()
    {
        var e = new Event { Title = "Meetup", Venue = "Mumbai", StartsAt = DateTimeOffset.UtcNow.AddDays(1) };
        var b = new Booking { EventId = e.Id, CustomerId = Guid.NewGuid(), Quantity = 2 };
        var job = EmailJobs.Confirmation(b, e, "customer@example.invalid");
        Assert.Equal(JobType.BookingConfirmation, job.Type);
        Assert.Equal(JobStatus.Pending, job.State);
        Assert.Contains(b.Id.ToString(), job.TextBody);
        Assert.Contains("Tickets: 2", job.TextBody);
    }

    [Fact]
    public void EventNotificationHasStableCustomerVersionKey()
    {
        var e = new Event { Title = "Meetup", Venue = "New venue", Version = 2, Benchmark = true };
        var customer = Guid.NewGuid();
        var first = EmailJobs.Updated(e, customer, "customer@example.invalid");
        var second = EmailJobs.Updated(e, customer, "customer@example.invalid");
        Assert.Equal(first.DedupeKey, second.DedupeKey);
        Assert.Contains("New venue", first.TextBody);
        Assert.Equal(JobStatus.Suppressed, first.State);
    }

    [Fact]
    public async Task BrevoRequestContainsMessageAndStableIdempotencyKey()
    {
        var job = new EmailJob { Recipient = "customer@example.invalid", Subject = "Confirmed", TextBody = "Booking 123" };
        using var http = new HttpClient(new FakeHandler(async (request, ct) =>
        {
            Assert.Equal("https://api.brevo.com/v3/smtp/email", request.RequestUri!.ToString());
            Assert.Equal("test-key", request.Headers.GetValues("api-key").Single());
            using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            var root = payload.RootElement;
            Assert.Equal("sender@example.invalid", root.GetProperty("sender").GetProperty("email").GetString());
            Assert.Equal(job.Recipient, root.GetProperty("to")[0].GetProperty("email").GetString());
            Assert.Equal(job.TextBody, root.GetProperty("textContent").GetString());
            Assert.Equal(job.Id.ToString(), root.GetProperty("headers").GetProperty("idempotencyKey").GetString());
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("{\"messageId\":\"mock-provider-id\"}")
            };
        }));
        var sender = new BrevoEmailSender(http, new EmailSettings { ApiKey = "test-key", FromEmail = "sender@example.invalid" });
        Assert.Equal("mock-provider-id", await sender.SendAsync(job, CancellationToken.None));
    }

    [Fact]
    public async Task RejectedEmailDoesNotAppearSuccessful()
    {
        using var http = new HttpClient(new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests))));
        var sender = new BrevoEmailSender(http, new EmailSettings { ApiKey = "test-key", FromEmail = "sender@example.invalid" });
        await Assert.ThrowsAsync<HttpRequestException>(() => sender.SendAsync(new EmailJob(), CancellationToken.None));
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
