using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EventBooking.Api.Data;

public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<BookingDbContext>
{
    public BookingDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=EventBooking;Trusted_Connection=True;TrustServerCertificate=True";
        return new BookingDbContext(new DbContextOptionsBuilder<BookingDbContext>().UseSqlServer(connection).Options);
    }
}
