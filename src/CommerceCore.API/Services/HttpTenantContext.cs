using System.Security.Claims;
using CommerceCore.Application.Interfaces;
using CommerceCore.Domain.Enums;
using CommerceCore.Infrastructure.Data.Seed;

namespace CommerceCore.API.Services;

public sealed class HttpTenantContext(
    IHttpContextAccessor httpContextAccessor,
    IHostEnvironment hostEnvironment) : ITenantContext
{
    public const string TenantHeaderName = "X-Tenant-Id";

    public Guid TenantId
    {
        get
        {
            var context = httpContextAccessor.HttpContext;
            if (context?.User?.Identity?.IsAuthenticated == true)
            {
                var claimTenant = context.User.FindFirstValue("tenant_id");
                if (Guid.TryParse(claimTenant, out var claimTenantId) && claimTenantId != Guid.Empty)
                {
                    return claimTenantId;
                }

                throw new UnauthorizedAccessException(
                    "Authenticated token is missing a valid 'tenant_id' claim.");
            }

            if (hostEnvironment.IsDevelopment())
            {
                if (context is not null &&
                    context.Request.Headers.TryGetValue(TenantHeaderName, out var headerValues) &&
                    Guid.TryParse(headerValues.FirstOrDefault(), out var headerTenantId) &&
                    headerTenantId != Guid.Empty)
                {
                    return headerTenantId;
                }

                return CommerceDbSeeder.DeltaTenantId;
            }

            throw new UnauthorizedAccessException("Tenant context requires an authenticated request.");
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
            return user?.FindFirstValue(ClaimTypes.Role) ?? AppRoles.Cashier;
        }
    }
}
