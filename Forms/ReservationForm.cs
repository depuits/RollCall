using System.ComponentModel.DataAnnotations;
using RollCall.Data;
using RollCall.Services;

namespace RollCall.Forms;

public class ReservationForm
{
    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    [Required, StringLength(100)]
    public string Game { get; set; } = "";

    [StringLength(1000)]
    public string? Description { get; set; }

    [Range(1, 50, ErrorMessage = "You need at least one table.")]
    public int TablesRequired { get; set; } = 1;

    [Range(1, 50, ErrorMessage = "There must be room for at least one player.")]
    public int MaxParticipants { get; set; } = 4;

    public ReservationInput ToInput() => new(
        Name.Trim(),
        Game.Trim(),
        string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        TablesRequired,
        MaxParticipants);

	public static ReservationForm FromEntity(Reservation r) => new()
	{
		Name = r.Name,
		Game = r.Game,
		Description = r.Description,
		TablesRequired = r.TablesRequired,
		MaxParticipants = r.MaxParticipants
	};
}