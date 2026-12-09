using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace RollCall.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<GameNight> GameNights => Set<GameNight>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<ReservationParticipant> Participants => Set<ReservationParticipant>();

    // SQLite can't sort or compare DateTimeOffset in queries, so store it as UTC ticks.
    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();
    }


    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>().HasIndex(u => u.ExternalId).IsUnique();

        b.Entity<Reservation>()
            .HasOne(r => r.Owner)
            .WithMany(u => u.Reservations)
            .HasForeignKey(r => r.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        b.Entity<ReservationParticipant>()
            .HasOne(p => p.User)
            .WithMany(u => u.Participations)
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        // A user can only join a reservation once
        b.Entity<ReservationParticipant>()
            .HasIndex(p => new { p.ReservationId, p.UserId })
            .IsUnique();
    }
}

public class UtcTicksConverter() : ValueConverter<DateTimeOffset, long>(
    v => v.UtcTicks,
    v => new DateTimeOffset(v, TimeSpan.Zero));
