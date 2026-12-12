using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Shopping.Api.Middleware;
using Shopping.Api.PublicApi;
using Shopping.Application.Conversations;

namespace Shopping.Api.Controllers;

/// <summary>
/// Public chat API (Angular). The owner comes from the server-signed cookie, never from the request body; another owner's
/// conversation is answered exactly like a missing one (404). Responses are the public contract only: text, verification
/// status and product cards from live data — no trace, refs, prompts or model output.
/// </summary>
[ApiController]
[Route("api/conversations")]
[Produces("application/json")]
public sealed class ConversationsController(ConversationService conversations, OwnerCookie owners) : ControllerBase
{
    [HttpPost]
    [EnableRateLimiting(PublicRateLimiting.Conversations)]
    public async Task<ActionResult<ConversationDto>> Create(CancellationToken ct)
    {
        var created = await conversations.CreateAsync(owners.Ensure(HttpContext), ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ConversationDto>> Get(Guid id, CancellationToken ct) =>
        await conversations.GetAsync(id, owners.Read(HttpContext), ct) is { } conversation ? conversation : NotFoundProblem();

    /// <summary>One chat turn. Retrying with the same clientMessageId returns the saved turn; one turn at a time (409).</summary>
    [HttpPost("{id:guid}/messages")]
    [Consumes("application/json")]
    [EnableRateLimiting(PublicRateLimiting.Messages)]
    public async Task<ActionResult<TurnDto>> Send(Guid id, [FromBody] SendMessageRequest request, CancellationToken ct) =>
        await conversations.SendAsync(id, owners.Read(HttpContext), request, CorrelationIdMiddleware.Get(HttpContext), ct) is { } turn
            ? turn
            : NotFoundProblem();

    private ObjectResult NotFoundProblem()
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status404NotFound, "Conversation not found.");
        problem.Extensions["code"] = "conversation_not_found";
        problem.Extensions["correlationId"] = CorrelationIdMiddleware.Get(HttpContext);
        return new ObjectResult(problem) { StatusCode = StatusCodes.Status404NotFound };
    }
}
