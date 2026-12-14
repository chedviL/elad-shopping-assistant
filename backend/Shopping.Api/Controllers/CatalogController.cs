using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shopping.Api.Middleware;
using Shopping.Application.Catalog.Storefront;

namespace Shopping.Api.Controllers;

/// <summary>
/// Read-only storefront API (Angular), signed-in users only: category navigation, product lists and the product page.
/// No AI and no conversation state; the global /api rate limit applies. Not cached by the browser: prices, stock and
/// signed image URLs are read live.
/// </summary>
[ApiController]
[Authorize]
[Route("api/catalog")]
[Produces("application/json")]
public sealed class CatalogController(StorefrontService storefront) : ControllerBase
{
    [HttpGet("categories")]
    public Task<CategoryTreeDto> Categories(CancellationToken ct) => storefront.GetCategoriesAsync(ct);

    /// <summary>Products in catalog order. category = a category slug (its subcategories included).</summary>
    [HttpGet("products")]
    public Task<ProductPageDto> Products([FromQuery] string? category, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        storefront.ListProductsAsync(category, page, pageSize, ct);

    [HttpGet("products/{slug}")]
    public async Task<ActionResult<ProductDetailsDto>> Product(string slug, CancellationToken ct)
    {
        if (await storefront.GetProductAsync(slug, ct) is { } product) return product;
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status404NotFound, "Product not found.");
        problem.Extensions["code"] = "product_not_found";
        problem.Extensions["correlationId"] = CorrelationIdMiddleware.Get(HttpContext);
        return new ObjectResult(problem) { StatusCode = StatusCodes.Status404NotFound };
    }
}
