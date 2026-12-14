using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Shopping.Api.Authentication;
using Shopping.Api.Middleware;
using Shopping.Api.PublicApi;
using Shopping.Application.Conversations;

namespace Shopping.Api.Controllers;

/// <summary>
/// Public chat API (Angular), signed-in users only. The owner is the user of the server-validated session cookie, never
/// anything in the request; another user's conversation is answered exactly like a missing one (404), for every action.
/// Responses are the public contract only: text, verification status and product cards from live data — no trace, refs,
/// prompts or model output. Every state-changing call carries the anti-forgery header.
/// </summary>
[ApiController]
[Authorize]
[ValidateCsrf]
[Route("api/conversations")]
[Produces("application/json")]
public sealed class ConversationsController(ConversationService conversations) : ControllerBase
{
    /// <summary>The user's conversations, most recently updated first (no messages). cursor = the previous page's nextCursor.</summary>
    [HttpGet]
    public Task<ConversationListDto> List([FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken ct) =>
        conversations.ListAsync(User.UserId(), cursor, limit, ct);

    [HttpPost]
    [EnableRateLimiting(PublicRateLimiting.Conversations)]
    public async Task<ActionResult<ConversationDto>> Create(CancellationToken ct)
    {
        var created = await conversations.CreateAsync(User.UserId(), ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ConversationDto>> Get(Guid id, CancellationToken ct) =>
        await conversations.GetAsync(id, User.UserId(), ct) is { } conversation ? conversation : NotFoundProblem();

    /// <summary>One chat turn. Retrying with the same clientMessageId returns the saved turn; one turn at a time (409).</summary>
    [HttpPost("{id:guid}/messages")]
    [Consumes("application/json")]
    [EnableRateLimiting(PublicRateLimiting.Messages)]
    public async Task<ActionResult<TurnDto>> Send(Guid id, [FromBody] SendMessageRequest request, CancellationToken ct) =>
        await conversations.SendAsync(id, User.UserId(), request, CorrelationIdMiddleware.Get(HttpContext), ct) is { } turn
            ? turn
            : NotFoundProblem();

    /// <summary>Deletes the conversation for good (messages, context, recommendations). A running turn cannot restore it.</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        await conversations.DeleteAsync(id, User.UserId(), ct) ? NoContent() : NotFoundProblem();

    /// <summary>Deletes every conversation of the signed-in user (only theirs; the account itself stays).</summary>
    [HttpDelete]
    public async Task<DeleteAllConversationsDto> DeleteAll(CancellationToken ct) =>
        new(await conversations.DeleteAllAsync(User.UserId(), ct));

    private ObjectResult NotFoundProblem()
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status404NotFound, "Conversation not found.");
        problem.Extensions["code"] = "conversation_not_found";
        problem.Extensions["correlationId"] = CorrelationIdMiddleware.Get(HttpContext);
        return new ObjectResult(problem) { StatusCode = StatusCodes.Status404NotFound };
    }
}
