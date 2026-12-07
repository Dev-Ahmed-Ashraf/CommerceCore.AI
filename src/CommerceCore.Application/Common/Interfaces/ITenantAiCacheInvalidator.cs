namespace CommerceCore.Application.Common.Interfaces;

/// <summary>
/// Tracks per-tenant AI cache versions so that ingesting or deleting tenant knowledge
/// immediately invalidates all cached RAG responses for that tenant in O(1) time
/// without scanning or clearing other tenants' entries in IMemoryCache.
/// </summary>
public interface ITenantAiCacheInvalidator
{
    long GetTenantCacheVersion(Guid tenantId);

    void InvalidateTenantCache(Guid tenantId);
}
