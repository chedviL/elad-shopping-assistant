using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Shopping.Api;
using Shopping.Api.Authentication;
using Shopping.Api.Diagnostics;
using Shopping.Api.Middleware;
using Shopping.Application.Skeleton;
using Shopping.Infrastructure;
using Shopping.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// ---- Composition root ----
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddSingleton(TimeProvider.System);
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1 * 1024 * 1024);

builder.Services.AddInfrastructure();
builder.Services.AddScoped<SkeletonToolService>();
builder.Services.AddScoped<SkeletonRunService>();
builder.Services.AddScoped<SystemStatusService>();

builder.Services.AddOptions<DiagnosticsOptions>().BindConfiguration(DiagnosticsOptions.SectionName);
builder.Services.AddInternalServiceAuthentication();

var app = builder.Build();
StartupGuards.Validate(app);

// ---- HTTP pipeline ----
app.UseExceptionHandler();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment()) app.MapOpenApi();

// Liveness: the process answers. Readiness: PostgreSQL + pgvector are usable.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });
app.MapControllers();

// Local development convenience only. Cloud deployments run migrations as a separate, controlled step.
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ShoppingDbContext>().Database.MigrateAsync();
}

await app.RunAsync();

/// <summary>Exposed for WebApplicationFactory in integration tests.</summary>
public partial class Program;
