using System.Collections.Concurrent;
using CommerceCore.Application.Common.Interfaces;

namespace CommerceCore.Infrastructure.AI.Caching;

/// <summary>
/// Thread-safe singleton tracker for per-tenant AI response cache versions.
/// Incrementing a tenant's version changes every SHA-256 cache key generated for that tenant,
/// making stale RAG responses unreachable immediately while old entries expire naturally.
/// </summary>
public sealed class TenantAiCacheInvalidator : ITenantAiCacheInvalidator
{
    private readonly ConcurrentDictionary<Guid, long> _tenantVersions = new();

    public long GetTenantCacheVersion(Guid tenantId)
        => _tenantVersions.GetValueOrDefault(tenantId, 0L);

    public void InvalidateTenantCache(Guid tenantId)
        => _tenantVersions.AddOrUpdate(tenantId, 1L, static (_, current) => current + 1L);
}
