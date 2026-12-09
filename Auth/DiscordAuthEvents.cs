using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.EntityFrameworkCore;
using RollCall.Data;

namespace RollCall.Auth;

public static class DiscordAuthEvents
{
    // Runs right after Discord returns the token: is the user in our server (and role)?
    public static async Task CheckGuildMembership(OAuthCreatingTicketContext ctx)
    {
        var config = ctx.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        var guildId = config["Discord:GuildId"]!;
        var requiredRole = config["Discord:RequiredRoleId"];

        using var req = new HttpRequestMessage(HttpMethod.Get,
            $"https://discord.com/api/v10/users/@me/guilds/{guildId}/member");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ctx.AccessToken);

        using var res = await ctx.Backchannel.SendAsync(req, ctx.HttpContext.RequestAborted);
        if (!res.IsSuccessStatusCode) return; // not a member

        if (!string.IsNullOrEmpty(requiredRole))
        {
            using var doc = JsonDocument.Parse(
                await res.Content.ReadAsStringAsync(ctx.HttpContext.RequestAborted));
            var hasRole = doc.RootElement.TryGetProperty("roles", out var roles)
                && roles.EnumerateArray().Any(r => r.GetString() == requiredRole);
            if (!hasRole) return;
        }

        ctx.Identity!.AddClaim(new Claim("rollcall:member", "true"));
    }

    // Runs before the cookie is issued: reject non-members, create/update the User row
    public static async Task SignInUser(TicketReceivedContext ctx)
    {
        var principal = ctx.Principal;
        if (principal?.HasClaim("rollcall:member", "true") != true)
        {
            ctx.HandleResponse();
            ctx.Response.Redirect("/access-denied");
            return;
        }

        var externalId = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var displayName = principal.FindFirstValue("urn:discord:user:global_name")
                          ?? principal.FindFirstValue(ClaimTypes.Name)
                          ?? "Unknown";
        var avatarUrl = principal.FindFirstValue("urn:discord:avatar:url");

        var factory = ctx.HttpContext.RequestServices
            .GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using var db = await factory.CreateDbContextAsync();

        var user = await db.Users.FirstOrDefaultAsync(u => u.ExternalId == externalId);
        if (user is null)
        {
            user = new User
            {
                Id = Guid.NewGuid(),
                ExternalId = externalId,
                CreatedAt = DateTimeOffset.UtcNow,
                // The very first user to ever sign in becomes the admin
                IsAdmin = !await db.Users.AnyAsync()
            };
            db.Users.Add(user);
        }

        // Keep profile data fresh on every login
        user.DisplayName = displayName;
        user.AvatarUrl = avatarUrl;

        await db.SaveChangesAsync();

        var identity = (ClaimsIdentity)principal.Identity!;
        identity.AddClaim(new Claim("rollcall:userid", user.Id.ToString()));
        if (user.IsAdmin)
            identity.AddClaim(new Claim(ClaimTypes.Role, "Admin"));
    }

	// Runs on every request with a login cookie: is the role in the cookie still correct?
	public static async Task ValidateCookie(CookieValidatePrincipalContext ctx)
	{
		var principal = ctx.Principal;
		var valid = false;

		if (Guid.TryParse(principal?.FindFirstValue("rollcall:userid"), out var userId))
		{
			var factory = ctx.HttpContext.RequestServices
				.GetRequiredService<IDbContextFactory<AppDbContext>>();
			await using var db = await factory.CreateDbContextAsync();

			var isAdmin = await db.Users.AsNoTracking()
				.Where(u => u.Id == userId)
				.Select(u => (bool?)u.IsAdmin)
				.FirstOrDefaultAsync();

			valid = isAdmin is not null && isAdmin == principal!.IsInRole("Admin");
		}

		if (!valid)
		{
			ctx.RejectPrincipal();
			await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
		}
	}
}