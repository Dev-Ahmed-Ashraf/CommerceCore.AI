using CommerceCore.Application.Common.Behaviors;
using CommerceCore.Application.Common.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommerceCore.API.Middleware;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        logger.LogError(exception, "Unhandled exception while processing {Method} {Path}",
            httpContext.Request.Method, httpContext.Request.Path);

        var (statusCode, title, detail, errors) = exception switch
        {
            ValidationException validationEx => (
                StatusCodes.Status400BadRequest,
                "Validation Failed",
                "One or more validation errors occurred.",
                validationEx.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).ToArray())),

            DomainRuleException domainEx => (
                domainEx.StatusCode,
                "Business Rule Violation",
                domainEx.Message,
                null as IDictionary<string, string[]>),

            AiBudgetExceededException budgetEx => (
                StatusCodes.Status429TooManyRequests,
                "Daily AI Budget Exceeded",
                budgetEx.Message,
                null),

            DuplicateSupplierInvoiceException duplicateEx => (
                StatusCodes.Status409Conflict,
                "Duplicate Supplier Invoice",
                duplicateEx.Message,
                null),

            DbUpdateException dbEx when dbEx.InnerException?.Message.Contains(
                "IX_SupplierInvoices_TenantId_SupplierId_InvoiceNumber",
                StringComparison.OrdinalIgnoreCase) == true => (
                StatusCodes.Status409Conflict,
                "Duplicate Supplier Invoice",
                "This supplier invoice has already been ingested for this supplier.",
                null),

            UnauthorizedAccessException unauthorizedEx => (
                StatusCodes.Status403Forbidden,
                "Forbidden",
                unauthorizedEx.Message,
                null),

            _ => (
                StatusCodes.Status500InternalServerError,
                "Internal Server Error",
                "An unexpected error occurred while processing your request.",
                null)
        };

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };

        if (errors is not null)
        {
            problemDetails.Extensions["errors"] = errors;
        }

        if (exception is AiBudgetExceededException budgetExceeded)
        {
            problemDetails.Extensions["tenantId"] = budgetExceeded.TenantId;
            problemDetails.Extensions["todaySpendUsd"] = budgetExceeded.TodaySpendUsd;
            problemDetails.Extensions["dailyLimitUsd"] = budgetExceeded.DailyLimitUsd;
        }

        if (exception is DuplicateSupplierInvoiceException duplicateInvoice)
        {
            problemDetails.Extensions["existingInvoiceId"] = duplicateInvoice.ExistingInvoiceId;
            problemDetails.Extensions["invoiceNumber"] = duplicateInvoice.InvoiceNumber;
            problemDetails.Extensions["supplierId"] = duplicateInvoice.SupplierId;
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }
}
