using System.Net.Http.Json;
using System.Text.Json;
using EventBooking.Api.Data;
using EventBooking.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EventBooking.Api.Services;

public sealed class EmailSettings
{
    public string ApiKey { get; set; } = "";
    public string FromEmail { get; set; } = "";
    public string FromName { get; set; } = "Event Booking";
    public bool Configured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(FromEmail);
}

public interface IEmailSender
{
    Task<string> SendAsync(EmailJob job, CancellationToken ct);
}

public sealed class BrevoEmailSender(HttpClient http, EmailSettings settings) : IEmailSender
{
    public async Task<string> SendAsync(EmailJob job, CancellationToken ct)
    {
        if (!settings.Configured) throw new InvalidOperationException("Email provider has not been configured.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
        request.Headers.Add("api-key", settings.ApiKey);
        request.Content = JsonContent.Create(new
        {
            sender = new { email = settings.FromEmail, name = settings.FromName },
            to = new[] { new { email = job.Recipient } },
            subject = job.Subject,
            textContent = job.TextBody,
            headers = new { idempotencyKey = job.Id.ToString() }
        });
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Brevo returned HTTP {(int)response.StatusCode}.");

        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!json.RootElement.TryGetProperty("messageId", out var node) || string.IsNullOrWhiteSpace(node.GetString()))
            throw new InvalidOperationException("Email provider returned no message ID.");
        return node.GetString()!;
    }
}

public sealed class EmailJobProcessor(BookingDbContext db, IEmailSender sender, ILogger<EmailJobProcessor> logger)
{
    private const int MaximumAttempts = 5;

    public async Task<bool> ProcessOneAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        await db.EmailJobs.Where(x => x.State == JobStatus.Processing && x.LeaseUntil <= now && x.Attempts >= MaximumAttempts)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.State, JobStatus.Dead)
                .SetProperty(x => x.LeaseUntil, (DateTimeOffset?)null).SetProperty(x => x.LeaseToken, (Guid?)null)
                .SetProperty(x => x.LastError, "Final processing lease expired."), ct);

        var jobId = await Ready(now).OrderBy(x => x.AvailableAt).ThenBy(x => x.Id)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (jobId is null) return false;

        var lease = Guid.NewGuid();
        var claimed = await Ready(now).Where(x => x.Id == jobId).ExecuteUpdateAsync(set => set
            .SetProperty(x => x.State, JobStatus.Processing)
            .SetProperty(x => x.Attempts, x => x.Attempts + 1)
            .SetProperty(x => x.LeaseUntil, now.AddMinutes(1))
            .SetProperty(x => x.LeaseToken, lease), ct);
        if (claimed == 0) return true;

        var job = await db.EmailJobs.AsNoTracking().SingleAsync(x => x.Id == jobId && x.LeaseToken == lease, ct);
        try
        {
            // The network operation is outside any SQL transaction. Booking requests never await it.
            var messageId = await sender.SendAsync(job, ct);
            await db.EmailJobs.Where(x => x.Id == job.Id && x.LeaseToken == lease).ExecuteUpdateAsync(set => set
                .SetProperty(x => x.State, JobStatus.Sent)
                .SetProperty(x => x.ProviderMessageId, messageId)
                .SetProperty(x => x.SentAt, DateTimeOffset.UtcNow)
                .SetProperty(x => x.LeaseUntil, (DateTimeOffset?)null)
                .SetProperty(x => x.LeaseToken, (Guid?)null)
                .SetProperty(x => x.LastError, (string?)null), ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Email job {JobId} failed on attempt {Attempt}: {ErrorType}", job.Id, job.Attempts, ex.GetType().Name);
            var error = ex is HttpRequestException ? ex.Message : ex.GetType().Name;
            if (error.Length > 200) error = error[..200];
            var next = DateTimeOffset.UtcNow.AddSeconds(30 * Math.Pow(2, job.Attempts - 1));
            await db.EmailJobs.Where(x => x.Id == job.Id && x.LeaseToken == lease).ExecuteUpdateAsync(set => set
                .SetProperty(x => x.State, job.Attempts >= MaximumAttempts ? JobStatus.Dead : JobStatus.Pending)
                .SetProperty(x => x.AvailableAt, next)
                .SetProperty(x => x.LeaseUntil, (DateTimeOffset?)null)
                .SetProperty(x => x.LeaseToken, (Guid?)null)
                .SetProperty(x => x.LastError, error), ct);
        }
        return true;
    }

    private IQueryable<EmailJob> Ready(DateTimeOffset now) => db.EmailJobs.Where(x => x.Attempts < MaximumAttempts &&
        ((x.State == JobStatus.Pending && x.AvailableAt <= now) ||
         (x.State == JobStatus.Processing && x.LeaseUntil <= now)));
}

public sealed class EmailWorker(IServiceScopeFactory scopes, EmailSettings settings, ILogger<EmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Configured)
        {
            logger.LogWarning("Email credentials are missing. Jobs will remain pending until configuration is supplied.");
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<EmailJobProcessor>();
                var worked = await processor.ProcessOneAsync(stoppingToken);
                if (!worked) await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Background email queue sweep failed.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
