using Microsoft.EntityFrameworkCore;
using RollCall.Data;

namespace RollCall.Services;

public class UserService(IDbContextFactory<AppDbContext> factory)
{
    public async Task<List<User>> GetAllAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking()
            .OrderByDescending(u => u.IsAdmin)
            .ThenBy(u => u.DisplayName)
            .ToListAsync();
    }

    public async Task<ServiceResult> SetAdminAsync(Guid actingUserId, Guid targetUserId, bool makeAdmin)
    {
        await using var db = await factory.CreateDbContextAsync();

        // Check the acting user in the database, not in the cookie, because a
        // circuit can outlive a demotion
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == actingUserId);
        if (actor is null || !actor.IsAdmin)
            return ServiceResult.Fail("Only admins can change admin rights.");

        var target = await db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId);
        if (target is null)
            return ServiceResult.Fail("User not found.");

        if (target.IsAdmin == makeAdmin)
            return ServiceResult.Success();

        if (!makeAdmin)
        {
            if (target.Id == actingUserId)
                return ServiceResult.Fail("You can't remove your own admin rights.");

            // Defensive: with the rule above this can't normally happen
            if (await db.Users.CountAsync(u => u.IsAdmin) <= 1)
                return ServiceResult.Fail("There must always be at least one admin.");
        }

        target.IsAdmin = makeAdmin;
        await db.SaveChangesAsync();
        return ServiceResult.Success();
    }
}