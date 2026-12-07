namespace CommerceCore.Application.Common.Exceptions;

/// <summary>
/// Thrown when a tenant's daily AI spend reaches or exceeds its configured USD budget limit.
/// Mapped to HTTP 429 Too Many Requests by GlobalExceptionHandler.
/// </summary>
public sealed class AiBudgetExceededException(
    Guid tenantId,
    decimal todaySpendUsd,
    decimal dailyLimitUsd)
    : Exception($"Daily AI budget limit of ${dailyLimitUsd:F2} USD has been reached for tenant '{tenantId}' (today's spend: ${todaySpendUsd:F4} USD).")
{
    public Guid TenantId { get; } = tenantId;
    public decimal TodaySpendUsd { get; } = todaySpendUsd;
    public decimal DailyLimitUsd { get; } = dailyLimitUsd;
}
