using FreelanceLedger.Domain.Audit;
using FreelanceLedger.Infrastructure.Auditing;
using FreelanceLedger.Infrastructure.Auth;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;

namespace FreelanceLedger.Api.Middleware;

/// <summary>The tenant comes only from the verified access token, never from the request.</summary>
public sealed class TenantBinding(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context, ITenantContext tenant, Actor actor)
    {
        // Public endpoints resolve their tenant from the token or code they are given.
        var isPublic = context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null;
        if (!isPublic && Guid.TryParse(context.User.FindFirst(AuthService.TenantClaim)?.Value, out var id))
            tenant.Use(id);

        // A public route is a client acting through a link; sign-in routes run before anyone is known.
        actor.Type = !isPublic ? ActorType.User
            : context.Request.Path.StartsWithSegments("/api/v1/public") ? ActorType.Client : ActorType.System;
        actor.Id = !isPublic && Guid.TryParse(context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var user) ? user : null;
        actor.Ip = context.Connection.RemoteIpAddress?.ToString();
        var agent = context.Request.Headers.UserAgent.ToString();
        actor.UserAgent = agent.Length == 0 ? null : agent.Length > 500 ? agent[..500] : agent;
        return next(context);
    }
}
