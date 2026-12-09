using System.ComponentModel.DataAnnotations;
using RollCall.Data;

namespace RollCall.Forms;

public class GameNightForm
{
    [Required, StringLength(100)]
    public string Title { get; set; } = "";

    [StringLength(2000)]
    public string? Description { get; set; }

    [StringLength(200)]
    public string? Location { get; set; }

    public DateTime Date { get; set; }
    public DateTime OpensAt { get; set; }
    public DateTime ClosesAt { get; set; }

    [Range(1, 100)]
    public int TotalTables { get; set; } = 5;

    public bool IsPublished { get; set; }

    public static GameNightForm CreateDefault(TimeProvider time)
    {
        var now = time.GetLocalNow().DateTime;
        var date = now.Date.AddDays(7);
        return new GameNightForm
        {
            Date = date,
            OpensAt = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0),
            ClosesAt = date.AddHours(18)
        };
    }

    public static GameNightForm FromEntity(GameNight n, TimeZoneInfo tz) => new()
    {
        Title = n.Title,
        Description = n.Description,
        Location = n.Location,
        Date = n.Date,
        OpensAt = TimeZoneInfo.ConvertTime(n.OpensAt, tz).DateTime,
        ClosesAt = TimeZoneInfo.ConvertTime(n.ClosesAt, tz).DateTime,
        TotalTables = n.TotalTables,
        IsPublished = n.IsPublished
    };

    public GameNight ToEntity(TimeZoneInfo tz) => new()
    {
        Title = Title,
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        Location = string.IsNullOrWhiteSpace(Location) ? null : Location.Trim(),
        Date = Date.Date,
        OpensAt = ToOffset(OpensAt, tz),
        ClosesAt = ToOffset(ClosesAt, tz),
        TotalTables = TotalTables,
        IsPublished = IsPublished
    };

    private static DateTimeOffset ToOffset(DateTime local, TimeZoneInfo tz)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, tz.GetUtcOffset(unspecified));
    }
}