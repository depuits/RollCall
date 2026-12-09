namespace RollCall.Data;

public class Reservation
{
    public Guid Id { get; set; }

    public Guid GameNightId { get; set; }
    public GameNight GameNight { get; set; } = null!;

    public Guid OwnerId { get; set; }
    public User Owner { get; set; } = null!;

    public string Name { get; set; } = "";
    public string Game { get; set; } = "";
    public string? Description { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public int TablesRequired { get; set; }
    public int MaxParticipants { get; set; }

    public ReservationStatus Status { get; set; }

	public List<ReservationParticipant> Participants { get; set; } = new();
}
