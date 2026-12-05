using System.Security.Claims;
using CommerceCore.Application.Interfaces;
using CommerceCore.Domain.Enums;
using CommerceCore.Infrastructure.Data.Seed;

namespace CommerceCore.API.Services;

public sealed class HttpTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext
{
    public const string TenantHeaderName = "X-Tenant-Id";

    public Guid TenantId
    {
        get
        {
            var context = httpContextAccessor.HttpContext;
            if (context is not null)
            {
                if (context.Request.Headers.TryGetValue(TenantHeaderName, out var headerValues) &&
                    Guid.TryParse(headerValues.FirstOrDefault(), out var headerTenantId))
                {
                    return headerTenantId;
                }

                var claimTenant = context.User.FindFirstValue("tenant_id");
                if (Guid.TryParse(claimTenant, out var claimTenantId))
                {
                    return claimTenantId;
                }
            }

            return CommerceDbSeeder.DeltaTenantId;
        }
    }

    public string UserId
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            return user?.FindFirstValue(ClaimTypes.Email)
                ?? user?.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? "anonymous@commercecore.ai";
        }
    }

    public string UserRole
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            return user?.FindFirstValue(ClaimTypes.Role) ?? AppRoles.Admin;
        }
    }
}
