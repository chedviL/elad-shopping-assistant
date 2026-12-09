"""Request-scoped context for logging (asyncio-safe: each request task has its own value)."""

from contextvars import ContextVar

# Set once per request by the correlation_id dependency; read by any layer that logs (e.g. providers),
# so the id does not have to be threaded through every function signature.
correlation_id_var: ContextVar[str] = ContextVar("correlation_id", default="-")
