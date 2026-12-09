using Microsoft.EntityFrameworkCore;
using RollCall.Data;

namespace RollCall.Services;

public record GameNightSummary(GameNight Night, int TablesTaken)
{
    public int TablesFree => Night.TotalTables - TablesTaken;
}

public class GameNightService(IDbContextFactory<AppDbContext> factory, TimeProvider time)
{
    // Upcoming nights (today and later) with the number of tables already reserved
    public async Task<List<GameNightSummary>> GetUpcomingAsync(bool includeUnpublished = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        var today = time.GetLocalNow().Date;

        var query = db.GameNights.AsNoTracking().Where(g => g.Date >= today);
        if (!includeUnpublished)
            query = query.Where(g => g.IsPublished);

        return await query
            .OrderBy(g => g.Date)
            .Select(g => new GameNightSummary(
                g,
                g.Reservations
                    .Where(r => r.Status == ReservationStatus.Open)
                    .Sum(r => r.TablesRequired)))
            .ToListAsync();
    }

	// Every night (past, future, unpublished) for the admin list
	public async Task<List<GameNightSummary>> GetAllAsync()
	{
		await using var db = await factory.CreateDbContextAsync();

		return await db.GameNights.AsNoTracking()
			.OrderByDescending(g => g.Date)
			.Select(g => new GameNightSummary(
				g,
				g.Reservations
					.Where(r => r.Status == ReservationStatus.Open)
					.Sum(r => r.TablesRequired)))
			.ToListAsync();
	}

    // One night including its reservations, owners and participants
    public async Task<GameNight?> GetAsync(Guid id, bool includeUnpublished = false)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.GameNights.AsNoTracking()
            .AsSplitQuery()
            .Include(g => g.Reservations).ThenInclude(r => r.Owner)
            .Include(g => g.Reservations).ThenInclude(r => r.Participants).ThenInclude(p => p.User)
            .FirstOrDefaultAsync(g => g.Id == id && (includeUnpublished || g.IsPublished));
    }

    public async Task<ServiceResult<Guid>> CreateAsync(GameNight input)
    {
        var error = Validate(input);
        if (error is not null) return ServiceResult<Guid>.Fail(error);

		if (input.Date.Date < time.GetLocalNow().Date)
			return ServiceResult<Guid>.Fail("The date can't be in the past.");

        await using var db = await factory.CreateDbContextAsync();
        var night = new GameNight { Id = Guid.NewGuid() };
        Apply(night, input);
        db.GameNights.Add(night);
        await db.SaveChangesAsync();

        return ServiceResult<Guid>.Success(night.Id);
    }

    public async Task<ServiceResult> UpdateAsync(Guid id, GameNight input)
    {
        var error = Validate(input);
        if (error is not null) return ServiceResult.Fail(error);

        await using var db = await factory.CreateDbContextAsync();
        var night = await db.GameNights.FirstOrDefaultAsync(g => g.Id == id);
        if (night is null) return ServiceResult.Fail("Game night not found.");

		// Only block a past date when the date is being changed,
		// so an old night can still be edited (for example to fix a typo)
		if (input.Date.Date != night.Date.Date && input.Date.Date < time.GetLocalNow().Date)
			return ServiceResult.Fail("The date can't be moved to the past.");

        var taken = await db.Reservations
            .Where(r => r.GameNightId == id && r.Status == ReservationStatus.Open)
            .SumAsync(r => r.TablesRequired);
        if (input.TotalTables < taken)
            return ServiceResult.Fail(
                $"{taken} tables are already reserved, so the total can't go below that.");

        Apply(night, input);
        await db.SaveChangesAsync();
        return ServiceResult.Success();
    }

	public async Task<ServiceResult> DeleteAsync(Guid id)
	{
		await using var db = await factory.CreateDbContextAsync();
		var night = await db.GameNights.FirstOrDefaultAsync(g => g.Id == id);
		if (night is null) return ServiceResult.Fail("Game night not found.");

		// Reservations and their participants are removed by the cascade delete
		db.GameNights.Remove(night);
		await db.SaveChangesAsync();
		return ServiceResult.Success();
	}

    private static string? Validate(GameNight g)
    {
        if (string.IsNullOrWhiteSpace(g.Title)) return "Title is required.";
        if (g.TotalTables < 1) return "There must be at least one table.";
        if (g.ClosesAt <= g.OpensAt) return "Closing time must be after opening time.";
        return null;
    }

    private static void Apply(GameNight target, GameNight source)
    {
        target.Title = source.Title.Trim();
        target.Description = source.Description;
        target.Location = source.Location;
        target.Date = source.Date;
        target.OpensAt = source.OpensAt;
        target.ClosesAt = source.ClosesAt;
        target.TotalTables = source.TotalTables;
        target.IsPublished = source.IsPublished;
    }
}