namespace RollCall.Data;

public class GameNight
{
    public Guid Id { get; set; }

    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Location { get; set; }

    public DateTime Date { get; set; }

    public DateTimeOffset OpensAt { get; set; }
    public DateTimeOffset ClosesAt { get; set; }

    public int TotalTables { get; set; }
    public bool IsPublished { get; set; }

    public List<Reservation> Reservations { get; set; } = new();
}
