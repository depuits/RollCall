using RollCall.Data;

namespace RollCall.Services;

public enum BookingState { NotOpenYet, Open, Full, Closed }

public static class GameNightExtensions
{
    public static BookingState GetBookingState(this GameNight night, DateTimeOffset now, int tablesTaken)
    {
        if (now < night.OpensAt) return BookingState.NotOpenYet;
        if (now > night.ClosesAt) return BookingState.Closed;
        return tablesTaken >= night.TotalTables ? BookingState.Full : BookingState.Open;
    }

	public static bool IsWindowOpen(this GameNight night, DateTimeOffset now) => now >= night.OpensAt && now <= night.ClosesAt;
}
