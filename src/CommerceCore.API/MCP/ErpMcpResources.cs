using CommerceCore.Application.Interfaces;
using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Text.Json;

namespace CommerceCore.API.MCP
{
    [McpServerResourceType]
    public sealed class ErpMcpResources(
        ITenantRepository tenantRepository,
        McpTenantResolver tenantResolver)
    {
        [McpServerResource(
            UriTemplate = "commercecore://tenant/profile",
            Name = "Active Tenant Profile",
            MimeType = "application/json")]
        [Description("Read-only metadata for the currently authenticated tenant (company name, currency, and branches).")]
        public async Task<string> GetActiveTenantProfileAsync(CancellationToken ct = default)
        {
            var tenantId = tenantResolver.ResolveTenantId();
            var tenant = await tenantRepository.GetByIdAsync(tenantId, ct);

            if (tenant is null)
                return JsonSerializer.Serialize(new { Error = "Tenant not found." });

            return JsonSerializer.Serialize(new
            {
                tenant.Name,
                tenant.Currency,
                Branches = tenant.Branches
                    .Select(b   => new
                    {
                        b.Name,
                        b.Location
                    }),
            });
        }
    }
}
