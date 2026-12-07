namespace CommerceCore.Application.Common.Options;

/// <summary>
/// Configuration options for Phase 4 production AI guardrails and HTTP resilience.
/// Bound from the "AiGuardrails" configuration section.
/// </summary>
public sealed class AiGuardrailsOptions
{
    public const string SectionName = "AiGuardrails";

    public decimal DefaultDailyBudgetUsd { get; set; } = 1.00m;

    public int BudgetCacheSeconds { get; set; } = 30;

    public int MaxRetries { get; set; } = 2;

    public int RequestTimeoutSeconds { get; set; } = 45;
}
