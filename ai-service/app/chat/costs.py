"""Model cost per turn, from the token counts the provider reports (for the trace and the API budget).

Prices are USD per million tokens, list prices at the time of writing; a model not in the table reports None
(never a guessed price). Anthropic cache writes are the 5-minute TTL (1.25x input).
"""

from collections.abc import Iterable

from app.chat.schemas import LlmCallTrace

# model -> (input, output, cache read, cache write)
PRICES_PER_MTOK: dict[str, tuple[float, float, float, float]] = {
    "claude-sonnet-5-5": (2.00, 10.00, 0.10, 2.50),
}


def llm_cost_usd(model: str, calls: Iterable[LlmCallTrace]) -> float | None:
    prices = PRICES_PER_MTOK.get(model)
    if prices is None:
        return None
    price_in, price_out, price_read, price_write = prices
    total = 0.0
    for c in calls:
        read, write = c.cache_read_tokens or 0, c.cache_write_tokens or 0
        uncached = max((c.prompt_tokens or 0) - read - write, 0)
        total += (
            uncached * price_in + read * price_read + write * price_write + (c.output_tokens or 0) * price_out
        )
    return round(total / 1_000_000, 6)
