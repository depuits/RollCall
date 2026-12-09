using System.Security.Claims;

namespace RollCall.Data;

public static class UserExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal user)
        => Guid.TryParse(user.FindFirstValue("rollcall:userid"), out var id) ? id : null;
}
