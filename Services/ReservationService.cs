using Microsoft.EntityFrameworkCore;
using RollCall.Data;

namespace RollCall.Services;

public record ReservationInput(
    string Name, string Game, string? Description, int TablesRequired, int MaxParticipants);

public class ReservationService(
	IDbContextFactory<AppDbContext> factory,
	TimeProvider time,
    ILogger<ReservationService> logger)
{
	// Reservations a user takes part in (as host or player), soonest night first
	public async Task<List<Reservation>> GetUserReservationsAsync(
		Guid userId, bool includePast = false, bool includeCancelled = false)
	{
		await using var db = await factory.CreateDbContextAsync();
		var today = time.GetLocalNow().Date;

		IQueryable<Reservation> query = db.Reservations.AsNoTracking()
			.AsSplitQuery()
			.Include(r => r.GameNight)
			.Include(r => r.Owner)
			.Include(r => r.Participants).ThenInclude(p => p.User)
			.Where(r => r.GameNight.IsPublished
					&& r.Participants.Any(p => p.UserId == userId));

		if (!includeCancelled)
			query = query.Where(r => r.Status == ReservationStatus.Open);
		if (!includePast)
			query = query.Where(r => r.GameNight.Date >= today);

		return await query.OrderBy(r => r.GameNight.Date).ToListAsync();
	}

	private static string? ValidateInput(ReservationInput input)
	{
		if (string.IsNullOrWhiteSpace(input.Name)) return "Name is required.";
		if (string.IsNullOrWhiteSpace(input.Game)) return "Game is required.";
		if (input.TablesRequired < 1) return "You need at least one table.";
		if (input.MaxParticipants < 1) return "There must be room for at least one player.";
		return null;
	}

    public async Task<ServiceResult<Guid>> CreateAsync(
        Guid gameNightId, Guid ownerId, ReservationInput input)
    {
		var invalid = ValidateInput(input);
		if (invalid is not null) return ServiceResult<Guid>.Fail(invalid);

        await using var db = await factory.CreateDbContextAsync();

        var night = await db.GameNights.FirstOrDefaultAsync(g => g.Id == gameNightId);
        if (night is null || !night.IsPublished)
            return ServiceResult<Guid>.Fail("Game night not found.");

    	var now = time.GetUtcNow();
        if (now < night.OpensAt)
            return ServiceResult<Guid>.Fail("Reservations for this game night are not open yet.");
        if (now > night.ClosesAt)
            return ServiceResult<Guid>.Fail("Reservations for this game night are closed.");

        var owner = await db.Users.FirstOrDefaultAsync(u => u.Id == ownerId);
        if (owner is null)
            return ServiceResult<Guid>.Fail("User not found.");

		var existing = await FindExistingReservationNameAsync(db, gameNightId, ownerId);
		if (existing is not null)
			return ServiceResult<Guid>.Fail(
				$"You're already part of '{existing}' on this night.");

        var taken = await db.Reservations
            .Where(r => r.GameNightId == gameNightId && r.Status == ReservationStatus.Open)
            .SumAsync(r => r.TablesRequired);
        var free = night.TotalTables - taken;
        if (input.TablesRequired > free)
            return ServiceResult<Guid>.Fail(
                free == 0 ? "No tables left." : $"Only {free} table(s) left.");

        var reservation = new Reservation
        {
            Id = Guid.NewGuid(),
            GameNightId = gameNightId,
            OwnerId = ownerId,
            Name = input.Name.Trim(),
            Game = input.Game.Trim(),
            Description = input.Description,
            TablesRequired = input.TablesRequired,
            MaxParticipants = input.MaxParticipants,
            Status = ReservationStatus.Open,
            CreatedAt = now,
            UpdatedAt = now
        };

        // The owner takes the first seat
        reservation.Participants.Add(new ReservationParticipant
        {
            Id = Guid.NewGuid(),
            UserId = owner.Id,
            JoinedAt = now
        });

        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();

        return ServiceResult<Guid>.Success(reservation.Id);
    }

	public async Task<ServiceResult> JoinAsync(Guid reservationId, Guid userId)
	{
		await using var db = await factory.CreateDbContextAsync();

		var reservation = await db.Reservations
			.Include(r => r.GameNight)
			.Include(r => r.Participants)
			.FirstOrDefaultAsync(r => r.Id == reservationId);

		if (reservation is null || !reservation.GameNight.IsPublished)
			return ServiceResult.Fail("Reservation not found.");
		if (reservation.Status != ReservationStatus.Open)
			return ServiceResult.Fail("This reservation is no longer open.");

		var now = time.GetUtcNow();
		if (!reservation.GameNight.IsWindowOpen(now))
			return ServiceResult.Fail("Reservations for this game night are not open.");

		var existing = await FindExistingReservationNameAsync(
			db, reservation.GameNightId, userId);
		if (existing is not null)
			return ServiceResult.Fail($"You're already part of '{existing}' on this night. Leave it first.");

		if (reservation.Participants.Any(p => p.UserId == userId))
			return ServiceResult.Fail("You already joined this reservation.");
		if (reservation.Participants.Count >= reservation.MaxParticipants)
			return ServiceResult.Fail("This reservation is full.");

		var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
		if (user is null)
			return ServiceResult.Fail("User not found.");

		db.Participants.Add(new ReservationParticipant
		{
			Id = Guid.NewGuid(),
			ReservationId = reservationId,
			UserId = user.Id,
			JoinedAt = now
		});
		return await TrySaveAsync(db);
	}

	public async Task<ServiceResult> LeaveAsync(Guid reservationId, Guid userId)
	{
		await using var db = await factory.CreateDbContextAsync();

		var reservation = await db.Reservations
			.Include(r => r.Participants)
			.FirstOrDefaultAsync(r => r.Id == reservationId);

		if (reservation is null)
			return ServiceResult.Fail("Reservation not found.");
		if (reservation.Status != ReservationStatus.Open)
			return ServiceResult.Fail("This reservation is no longer open.");
		if (reservation.OwnerId == userId)
			return ServiceResult.Fail("The host can't leave. Cancel the reservation instead.");

		var participant = reservation.Participants.FirstOrDefault(p => p.UserId == userId);
		if (participant is null)
			return ServiceResult.Fail("You are not part of this reservation.");

		db.Participants.Remove(participant);
		return await TrySaveAsync(db);
	}

	// Name of the open reservation this user already takes part in on this night (host or player)
	private static Task<string?> FindExistingReservationNameAsync(AppDbContext db, Guid gameNightId, Guid userId)
		=> db.Participants
			.Where(p => p.UserId == userId
				&& p.Reservation.GameNightId == gameNightId
				&& p.Reservation.Status == ReservationStatus.Open)
			.Select(p => p.Reservation.Name)
			.FirstOrDefaultAsync();


	// Loads an open reservation and checks that the acting user is the host or an admin
	private static async Task<(Reservation? Reservation, bool IsAdmin, string? Error)>
		LoadManageableAsync(AppDbContext db, Guid reservationId, Guid actingUserId)
	{
		var actor = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == actingUserId);
		if (actor is null) return (null, false, "User not found.");

		var reservation = await db.Reservations
			.Include(r => r.GameNight)
			.Include(r => r.Participants)
			.FirstOrDefaultAsync(r => r.Id == reservationId);
		if (reservation is null) return (null, false, "Reservation not found.");

		if (reservation.OwnerId != actingUserId && !actor.IsAdmin)
			return (null, false, "Only the host or an admin can manage this reservation.");
		if (reservation.Status != ReservationStatus.Open)
			return (null, false, "This reservation is no longer open.");

		return (reservation, actor.IsAdmin, null);
	}

	public async Task<ServiceResult> UpdateAsync(
		Guid reservationId, Guid actingUserId, ReservationInput input)
	{
		var invalid = ValidateInput(input);
		if (invalid is not null) return ServiceResult.Fail(invalid);

		await using var db = await factory.CreateDbContextAsync();
		var (reservation, isAdmin, error) = await LoadManageableAsync(db, reservationId, actingUserId);
		if (reservation is null) return ServiceResult.Fail(error!);

		var now = time.GetUtcNow();
		if (!isAdmin && !reservation.GameNight.IsWindowOpen(now))
			return ServiceResult.Fail("The booking window is closed, so only an admin can change this.");

		var players = reservation.Participants.Count;
		if (input.MaxParticipants < players)
			return ServiceResult.Fail(
				$"{players} players are already in, so the maximum can't go below that.");

		if (input.TablesRequired > reservation.TablesRequired)
		{
			var takenByOthers = await db.Reservations
				.Where(r => r.GameNightId == reservation.GameNightId
						&& r.Status == ReservationStatus.Open
						&& r.Id != reservation.Id)
				.SumAsync(r => r.TablesRequired);
			var available = reservation.GameNight.TotalTables - takenByOthers;
			if (input.TablesRequired > available)
				return ServiceResult.Fail($"Only {available} table(s) available for this reservation.");
		}

		reservation.Name = input.Name.Trim();
		reservation.Game = input.Game.Trim();
		reservation.Description = input.Description;
		reservation.TablesRequired = input.TablesRequired;
		reservation.MaxParticipants = input.MaxParticipants;
		reservation.UpdatedAt = now;

		return await TrySaveAsync(db);
	}

	public async Task<ServiceResult> CancelAsync(Guid reservationId, Guid actingUserId)
	{
		await using var db = await factory.CreateDbContextAsync();
		var (reservation, _, error) = await LoadManageableAsync(db, reservationId, actingUserId);
		if (reservation is null) return ServiceResult.Fail(error!);

		reservation.Status = ReservationStatus.Cancelled;
		reservation.UpdatedAt = time.GetUtcNow();
		return await TrySaveAsync(db);
	}

	// Members who aren't part of any open reservation on this night yet
	public async Task<List<User>> GetAvailableUsersAsync(Guid gameNightId)
	{
		await using var db = await factory.CreateDbContextAsync();

		var takenIds = db.Participants
			.Where(p => p.UserId != null
				&& p.Reservation.GameNightId == gameNightId
				&& p.Reservation.Status == ReservationStatus.Open)
			.Select(p => p.UserId!.Value);

		return await db.Users.AsNoTracking()
			.Where(u => !takenIds.Contains(u.Id))
			.OrderBy(u => u.DisplayName)
			.ToListAsync();
	}

	public async Task<ServiceResult> AddMemberAsync(
		Guid reservationId, Guid actingUserId, Guid targetUserId)
	{
		await using var db = await factory.CreateDbContextAsync();
		var (reservation, isAdmin, error) = await LoadManageableAsync(db, reservationId, actingUserId);
		if (reservation is null) return ServiceResult.Fail(error!);

		var now = time.GetUtcNow();
		if (!isAdmin && !reservation.GameNight.IsWindowOpen(now))
			return ServiceResult.Fail("The booking window is closed, so only an admin can add players.");
		if (reservation.Participants.Count >= reservation.MaxParticipants)
			return ServiceResult.Fail("This reservation is full.");
		if (reservation.Participants.Any(p => p.UserId == targetUserId))
			return ServiceResult.Fail("That member is already in this reservation.");

		var target = await db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId);
		if (target is null)
			return ServiceResult.Fail("Member not found.");

		var existing = await FindExistingReservationNameAsync(db, reservation.GameNightId, targetUserId);
		if (existing is not null)
			return ServiceResult.Fail(
				$"{target.DisplayName} is already part of '{existing}' on this night.");

		db.Participants.Add(new ReservationParticipant
		{
			Id = Guid.NewGuid(),
			ReservationId = reservation.Id,
			UserId = target.Id,
			JoinedAt = now
		});
		reservation.UpdatedAt = now;

		return await TrySaveAsync(db);
	}

	public async Task<ServiceResult> AddGuestAsync(
		Guid reservationId, Guid actingUserId, string guestName)
	{
		guestName = guestName?.Trim() ?? "";
		if (guestName.Length == 0) return ServiceResult.Fail("Enter a name for the guest.");
		if (guestName.Length > 100) return ServiceResult.Fail("That name is too long.");

		await using var db = await factory.CreateDbContextAsync();
		var (reservation, isAdmin, error) = await LoadManageableAsync(db, reservationId, actingUserId);
		if (reservation is null) return ServiceResult.Fail(error!);

		var now = time.GetUtcNow();
		if (!isAdmin && !reservation.GameNight.IsWindowOpen(now))
			return ServiceResult.Fail("The booking window is closed, so only an admin can add players.");
		if (reservation.Participants.Count >= reservation.MaxParticipants)
			return ServiceResult.Fail("This reservation is full.");

		db.Participants.Add(new ReservationParticipant
		{
			Id = Guid.NewGuid(),
			ReservationId = reservation.Id,
			UserId = null,
			Name = guestName,
			JoinedAt = now
		});
		reservation.UpdatedAt = now;

		return await TrySaveAsync(db);
	}

	public async Task<ServiceResult> RemoveParticipantAsync(
		Guid reservationId, Guid actingUserId, Guid participantId)
	{
		await using var db = await factory.CreateDbContextAsync();
		var (reservation, _, error) = await LoadManageableAsync(db, reservationId, actingUserId);
		if (reservation is null) return ServiceResult.Fail(error!);

		var participant = reservation.Participants.FirstOrDefault(p => p.Id == participantId);
		if (participant is null) return ServiceResult.Fail("Player not found.");
		if (participant.UserId == reservation.OwnerId)
			return ServiceResult.Fail("The host can't be removed. Cancel the reservation instead.");

		db.Participants.Remove(participant);
		reservation.UpdatedAt = time.GetUtcNow();

		return await TrySaveAsync(db);
	}

	private async Task<ServiceResult> TrySaveAsync(AppDbContext db)
	{
		try
		{
			await db.SaveChangesAsync();
			return ServiceResult.Success();
		}
		catch (DbUpdateException ex)
		{
			logger.LogWarning(ex, "Saving reservation changes failed");
			return ServiceResult.Fail(
				"Someone else may have changed this reservation. Please try again.");
		}
	}
}
