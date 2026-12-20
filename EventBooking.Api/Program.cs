using System.Security.Cryptography;
using System.Text;
using EventBooking.Api.Data;
using EventBooking.Api.Models;
using EventBooking.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

var connection = config.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("Set ConnectionStrings__DefaultConnection to a SQL Server connection string.");
var jwt = config.GetSection("Jwt").Get<JwtSettings>() ?? new JwtSettings();
if (string.IsNullOrWhiteSpace(jwt.Key) && builder.Environment.IsDevelopment())
    jwt.Key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
if (Encoding.UTF8.GetByteCount(jwt.Key) < 32)
    throw new InvalidOperationException("Jwt__Key must be at least 32 bytes. Use a randomly generated secret.");
if (string.IsNullOrWhiteSpace(config["Registration:Code"]) || string.IsNullOrWhiteSpace(config["Registration:OrganizerCode"]))
    throw new InvalidOperationException("Configure Registration__Code and Registration__OrganizerCode.");

var email = config.GetSection("Email").Get<EmailSettings>() ?? new EmailSettings();
builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton(email);
builder.Services.AddDbContext<BookingDbContext>(options => options.UseSqlServer(connection));
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddSingleton<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddScoped<BookingService>();
builder.Services.AddScoped<EventService>();
builder.Services.AddScoped<EmailJobProcessor>();
builder.Services.AddHttpClient<IEmailSender, BrevoEmailSender>(client => client.Timeout = TimeSpan.FromSeconds(12));
builder.Services.AddHostedService<EmailWorker>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = jwt.Issuer,
        ValidateAudience = true, ValidAudience = jwt.Audience,
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(15),
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
        ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 }
    };
});
builder.Services.AddAuthorization();

var app = builder.Build();

app.Use(async (context, next) =>
{
    try { await next(); }
    catch (ApiException ex) when (!context.Response.HasStarted)
    {
        context.Response.StatusCode = ex.Status;
        await context.Response.WriteAsJsonAsync(new { error = new { code = ex.Code, message = ex.Message } });
    }
    catch (SqlException ex) when (!context.Response.HasStarted && ex.Number is -2 or 1205 or 1222 or 40501 or 40613)
    {
        app.Logger.LogWarning("SQL Server transient error {Number}", ex.Number);
        context.Response.StatusCode = 503;
        await context.Response.WriteAsJsonAsync(new { error = new { code = "DATABASE_BUSY", message = "Retry with the same idempotency key." } });
    }
    catch (Exception ex) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
    {
        app.Logger.LogError(ex, "Request processing failed.");
        context.Response.StatusCode = 500;
        await context.Response.WriteAsJsonAsync(new { error = new { code = "INTERNAL_ERROR", message = "Unexpected server error." } });
    }
});

if (config.GetValue("Database:ApplyMigrations", true))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<BookingDbContext>().Database.MigrateAsync();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapControllers();
app.MapGet("/", () => Results.Ok(new { name = "Event Booking API", framework = "ASP.NET Core", database = "SQL Server", documentation = "/openapi/v1.json", health = "/api/health" }));
app.MapGet("/api/health", async (BookingDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "ok", database = "SQL Server", emailConfigured = email.Configured })
        : Results.Json(new { status = "unavailable", database = "SQL Server", emailConfigured = email.Configured }, statusCode: 503));
app.Run();

public partial class Program;
