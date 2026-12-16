using FleetApi.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FleetApi.Data;

public sealed class FleetDbContext(DbContextOptions<FleetDbContext> options) : DbContext(options)
{
    // SQLite does not store DateTimeKind; mark every value read back as UTC.
    private static readonly ValueConverter<DateTime, DateTime> UtcConverter =
        new(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<TelemetryReading> TelemetryReadings => Set<TelemetryReading>();
    public DbSet<Alert> Alerts => Set<Alert>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Vehicle>(e =>
        {
            e.HasIndex(v => v.Vin).IsUnique();
            e.Property(v => v.Vin).HasMaxLength(17);
            e.Property(v => v.Name).HasMaxLength(100);
            e.Property(v => v.CreatedAtUtc).HasConversion(UtcConverter);
            e.HasMany(v => v.Readings).WithOne().HasForeignKey(r => r.VehicleId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(v => v.Alerts).WithOne().HasForeignKey(a => a.VehicleId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TelemetryReading>(e =>
        {
            e.Property(r => r.TimestampUtc).HasConversion(UtcConverter);
            e.HasIndex(r => new { r.VehicleId, r.TimestampUtc });
        });

        modelBuilder.Entity<Alert>(e =>
        {
            e.Property(a => a.Type).HasConversion<string>().HasMaxLength(32);
            e.Property(a => a.CreatedAtUtc).HasConversion(UtcConverter);
            e.HasOne(a => a.Reading).WithMany().HasForeignKey(a => a.TelemetryReadingId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
