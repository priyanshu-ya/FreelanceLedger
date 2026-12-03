using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace FreelanceLedger.Api.Common;

public static class CurrentUser
{
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(JwtRegisteredClaimNames.Sub)
                   ?? throw new InvalidOperationException("No signed-in user."));
}
