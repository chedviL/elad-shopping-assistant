using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;

namespace Shopping.Api.Diagnostics;

public sealed class DiagnosticsOptions
{
    public const string SectionName = "Diagnostics";

    /// <summary>
    /// Enables the walking-skeleton endpoints (status page, test run, test tools). Off by default.
    /// They trigger paid/quota-limited model calls, so they must never be public; StartupGuards
    /// refuses to start with this enabled outside Development.
    /// </summary>
    public bool Enabled { get; set; }
}

/// <summary>Returns 404 (as if the route did not exist) unless Diagnostics:Enabled is true.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class DiagnosticsOnlyAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var options = context.HttpContext.RequestServices.GetRequiredService<IOptions<DiagnosticsOptions>>().Value;
        if (!options.Enabled) context.Result = new NotFoundResult();
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
