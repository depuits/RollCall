namespace RollCall.Data;

public class ReservationParticipant
{
    public Guid Id { get; set; }

    public Guid ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;

    public Guid? UserId { get; set; }
    public User? User { get; set; }

	// Only set for guests (UserId == null). For users the name comes from the User row.
	public string? Name { get; set; }

	// Always use this in the UI. Requires the User to be loaded (Include).
	public string DisplayName => User?.DisplayName ?? Name ?? "Former member";

    public DateTimeOffset JoinedAt { get; set; }
}
