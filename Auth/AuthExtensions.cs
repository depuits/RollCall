using AspNet.Security.OAuth.Discord;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace RollCall.Auth;

public static class AuthExtensions
{
    public static IServiceCollection AddRollCallAuth(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddAuthentication(o =>
            {
                o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                o.DefaultChallengeScheme = DiscordAuthenticationDefaults.AuthenticationScheme;
            })
            .AddCookie(o =>
            {
                o.ExpireTimeSpan = TimeSpan.FromDays(7);
                o.SlidingExpiration = false;
    			o.Events.OnValidatePrincipal = DiscordAuthEvents.ValidateCookie;
            })
            .AddDiscord(o =>
            {
                o.ClientId = config["Discord:ClientId"]!;
                o.ClientSecret = config["Discord:ClientSecret"]!;
                o.Scope.Add("identify");
                o.Scope.Add("guilds.members.read");

                o.Events.OnCreatingTicket = DiscordAuthEvents.CheckGuildMembership;
                o.Events.OnTicketReceived = DiscordAuthEvents.SignInUser;
            });

        services.AddAuthorization();
        services.AddCascadingAuthenticationState();
        return services;
    }

    public static WebApplication MapAuthEndpoints(this WebApplication app)
    {
        app.MapGet("/login", (string? returnUrl) =>
        {
            // Only allow local redirects
            var target = !string.IsNullOrEmpty(returnUrl)
                && returnUrl.StartsWith('/')
                && !returnUrl.StartsWith("//")
                    ? returnUrl : "/";

            return Results.Challenge(
                new AuthenticationProperties { RedirectUri = target },
                [DiscordAuthenticationDefaults.AuthenticationScheme]);
        });

        app.MapPost("/logout", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Redirect("/");
        });

        return app;
    }
}