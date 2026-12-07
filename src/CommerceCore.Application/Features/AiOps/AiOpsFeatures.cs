using CommerceCore.Application.Common.Options;
using CommerceCore.Application.DTOs;
using CommerceCore.Application.Interfaces;
using MediatR;

namespace CommerceCore.Application.Features.AiOps;

public record GetAiOpsDashboardQuery(Guid TenantId) : IRequest<AiOpsDashboardDto>;

public sealed class GetAiOpsDashboardQueryHandler(
    IAiAuditLogRepository auditLogRepository,
    AiGuardrailsOptions guardrailsOptions)
    : IRequestHandler<GetAiOpsDashboardQuery, AiOpsDashboardDto>
{
    public async Task<AiOpsDashboardDto> Handle(GetAiOpsDashboardQuery request, CancellationToken ct)
    {
        var logs = await auditLogRepository.GetByTenantAsync(request.TenantId, 200, ct);
        var todaySpendUsd = decimal.Round(
            await auditLogRepository.GetTodaySpendUsdAsync(request.TenantId, ct),
            4,
            MidpointRounding.AwayFromZero);

        var dailyBudgetLimitUsd = Math.Max(0m, guardrailsOptions.DefaultDailyBudgetUsd);
        var budgetUsedPercent = dailyBudgetLimitUsd <= 0m
            ? 100.0
            : Math.Clamp(Math.Round((double)(todaySpendUsd / dailyBudgetLimitUsd * 100m), 1), 0.0, 100.0);

        var totalRequests = logs.Count;
        var totalInputTokens = logs.Sum(l => (long)l.InputTokens);
        var totalOutputTokens = logs.Sum(l => (long)l.OutputTokens);
        var totalTokens = totalInputTokens + totalOutputTokens;
        var totalCost = decimal.Round(logs.Sum(l => l.EstimatedCostUsd), 4, MidpointRounding.AwayFromZero);
        var cacheHitRate = totalRequests == 0
            ? 0.0
            : Math.Round(logs.Count(l => l.IsCacheHit) * 100.0 / totalRequests, 1);
        var avgLatency = totalRequests == 0
            ? 0.0
            : Math.Round(logs.Average(l => l.LatencyMs), 0);

        var logDtos = logs.Select(l => new AiAuditLogDto(
            l.Id,
            l.TenantId,
            l.UserId,
            l.FeatureName,
            l.ModelName,
            l.InputTokens,
            l.OutputTokens,
            l.InputTokens + l.OutputTokens,
            l.EstimatedCostUsd,
            l.LatencyMs,
            l.IsCacheHit,
            l.CreatedAt))
            .ToList();

        return new AiOpsDashboardDto(
            TotalRequests: totalRequests,
            TotalInputTokens: totalInputTokens,
            TotalOutputTokens: totalOutputTokens,
            TotalTokens: totalTokens,
            EstimatedTotalCostUsd: totalCost,
            CacheHitRatePercent: cacheHitRate,
            AverageLatencyMs: avgLatency,
            TodaySpendUsd: todaySpendUsd,
            DailyBudgetLimitUsd: dailyBudgetLimitUsd,
            BudgetUsedPercent: budgetUsedPercent,
            AuditLogs: logDtos);
    }
}
