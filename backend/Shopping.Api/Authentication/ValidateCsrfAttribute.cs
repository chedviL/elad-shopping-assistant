using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Shopping.Api.Middleware;

namespace Shopping.Api.Authentication;

/// <summary>
/// Anti-forgery check (ASP.NET Core IAntiforgery) for every state-changing request of a public controller, including
/// sign-in and sign-out. Safe methods pass. Runs after authentication/authorization, so an anonymous call to a protected
/// endpoint is still a 401. Failure: 400 ProblemDetails with code <c>csrf_failed</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ValidateCsrfAttribute : Attribute, IAsyncAuthorizationFilter, IOrderedFilter
{
    public int Order => 1000;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || HttpMethods.IsOptions(http.Request.Method))
            return;
        try
        {
            await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http);
        }
        catch (AntiforgeryValidationException)
        {
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The request could not be verified. Reload the page and try again.",
                Extensions = { ["code"] = "csrf_failed", ["correlationId"] = CorrelationIdMiddleware.Get(http) },
            };
            context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status400BadRequest };
        }
    }
}
