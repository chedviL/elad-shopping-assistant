using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Shopping.Application.Common;
using Shopping.Domain.Common;

namespace Shopping.Api.Middleware;

/// <summary>
/// Maps known exceptions to ProblemDetails with a stable machine-readable code. Never returns
/// stack traces or internal messages; unknown exceptions fall through to a generic 500. A 5xx title is
/// always the generic <see cref="UnavailableTitle"/>: the dependency's own message ("AI service returned
/// HTTP 500.") goes only to the log, with the correlation id the client gets for support.
/// </summary>
internal sealed class ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> logger)
    : IExceptionHandler
{
    internal const string UnavailableTitle = "The service is temporarily unavailable. Please try again.";

    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, code, title) = exception switch
        {
            RequestValidationException v => (StatusCodes.Status400BadRequest, v.Code, v.Message),
            DomainRuleException r => (StatusCodes.Status400BadRequest, r.Code, r.Message),
            UnprocessableRequestException u => (StatusCodes.Status422UnprocessableEntity, u.Code, u.Message),
            NotFoundException n => (StatusCodes.Status404NotFound, n.Code, n.Message),
            ConflictException c => (StatusCodes.Status409Conflict, c.Code, c.Message),
            DependencyUnavailableException d => (StatusCodes.Status503ServiceUnavailable, $"{d.Dependency}_unavailable", UnavailableTitle),
            _ => (0, string.Empty, string.Empty),
        };
        if (status == 0) return false;

        if (status >= 500)
            logger.LogWarning(exception, "Dependency failure: {Code} {Detail} (correlation {CorrelationId})",
                code, exception.Message, CorrelationIdMiddleware.Get(context));

        context.Response.StatusCode = status;
        var details = new ProblemDetails
        {
            Status = status,
            Title = title,
            Extensions = { ["code"] = code, ["correlationId"] = CorrelationIdMiddleware.Get(context) },
        };
        if (exception is UnprocessableRequestException { Path: not null } unprocessable) details.Extensions["path"] = unprocessable.Path;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = details,
        });
    }
}
