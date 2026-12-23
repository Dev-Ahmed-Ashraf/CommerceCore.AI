using System.Security.Claims;

namespace CommerceCore.API.MCP
{
    public sealed record McpUserContext(Guid TenantId, string UserId, string Role);

    public sealed class McpTenantResolver(
        IHttpContextAccessor httpContextAccessor,
        IHostEnvironment environment,
        IConfiguration configuration)
    {
        public McpUserContext ResolveContext()
        {
            var httpContext = httpContextAccessor.HttpContext
                ?? throw new UnauthorizedAccessException("HTTP context is unavailable.");

            var user = httpContext.User;

            // 1) المسار الرسمي والوحيد في Production: القراءة من JWT Claims الموثّقة فقط
            if (user?.Identity?.IsAuthenticated == true)
            {
                var claimTenant = user.FindFirst("tenant_id")?.Value;
                if (!Guid.TryParse(claimTenant, out var tenantId))
                    throw new UnauthorizedAccessException("Authenticated token is missing a valid 'tenant_id' claim.");

                var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value
                             ?? user.FindFirst("sub")?.Value
                             ?? "mcp-authenticated-user";

                var role = user.FindFirst(ClaimTypes.Role)?.Value
                           ?? user.FindFirst("role")?.Value
                           ?? "Cashier";

                return new McpUserContext(tenantId, userId, role);
            }

            // 2) ممنوع تماماً في Production: مسموح فقط محلياً لو عطّلت RequireAuthorization للتجربة
            if (environment.IsDevelopment())
            {
                var devTenant = configuration["Mcp:DevTenantId"];
                if (Guid.TryParse(devTenant, out var devTenantId))
                    return new McpUserContext(devTenantId, "dev-mcp-user", "Admin");
            }

            throw new UnauthorizedAccessException("Authentication is required to access CommerceCore MCP tools.");
        }

        public Guid ResolveTenantId() => ResolveContext().TenantId;
    }
}
