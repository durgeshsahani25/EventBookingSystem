using EventBooking.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EventBooking.Api.Data;

public sealed class BookingDbContext(DbContextOptions<BookingDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<EmailJob> EmailJobs => Set<EmailJob>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        var users = builder.Entity<AppUser>();
        users.HasIndex(x => x.Email).IsUnique();
        users.Property(x => x.Email).HasMaxLength(254);
        users.Property(x => x.Name).HasMaxLength(100);
        users.Property(x => x.Role).HasMaxLength(20);
        users.Property(x => x.PasswordHash).HasMaxLength(512);
        users.ToTable(t => t.HasCheckConstraint("CK_Users_Role", "[Role] IN ('Organizer','Customer')"));

        var events = builder.Entity<Event>();
        events.Property(x => x.Title).HasMaxLength(120);
        events.Property(x => x.Description).HasMaxLength(2000);
        events.Property(x => x.Venue).HasMaxLength(200);
        events.Property(x => x.Status).HasMaxLength(20);
        events.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OrganizerId).OnDelete(DeleteBehavior.Restrict);
        events.HasIndex(x => new { x.Benchmark, x.Status, x.StartsAt });
        events.HasIndex(x => new { x.OrganizerId, x.StartsAt });
        events.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Events_Inventory", "[Capacity] BETWEEN 1 AND 1000000 AND [Sold] BETWEEN 0 AND [Capacity]");
            t.HasCheckConstraint("CK_Events_Status", "[Status] IN ('Open','Cancelled')");
        });

        var bookings = builder.Entity<Booking>();
        bookings.Property(x => x.RequestKey).HasMaxLength(128).UseCollation("Latin1_General_100_BIN2");
        bookings.HasIndex(x => new { x.CustomerId, x.RequestKey }).IsUnique();
        bookings.HasIndex(x => new { x.EventId, x.CustomerId });
        bookings.HasIndex(x => new { x.CustomerId, x.CreatedAt });
        bookings.HasOne<Event>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        bookings.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        bookings.ToTable(t => t.HasCheckConstraint("CK_Bookings_Quantity", "[Quantity] BETWEEN 1 AND 10"));

        var jobs = builder.Entity<EmailJob>();
        jobs.Property(x => x.Recipient).HasMaxLength(254);
        jobs.Property(x => x.Subject).HasMaxLength(200);
        jobs.Property(x => x.TextBody).HasMaxLength(4000);
        jobs.Property(x => x.DedupeKey).HasMaxLength(200);
        jobs.Property(x => x.Type).HasMaxLength(30);
        jobs.Property(x => x.State).HasMaxLength(20);
        jobs.Property(x => x.ProviderMessageId).HasMaxLength(250);
        jobs.Property(x => x.LastError).HasMaxLength(200);
        jobs.HasIndex(x => x.DedupeKey).IsUnique();
        jobs.HasIndex(x => new { x.State, x.AvailableAt, x.LeaseUntil });
        jobs.HasIndex(x => new { x.EventId, x.CreatedAt });
        jobs.HasIndex(x => new { x.CustomerId, x.CreatedAt });
        jobs.HasOne<Event>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        jobs.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        jobs.HasOne<Booking>().WithMany().HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Restrict);
    }
}
