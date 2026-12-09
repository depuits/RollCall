namespace RollCall.Data;

public class User
{
    public Guid Id { get; set; }

    public string ExternalId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? AvatarUrl { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsAdmin { get; set; }

    public List<Reservation> Reservations { get; set; } = new();
    public List<ReservationParticipant> Participations { get; set; } = new();
}
