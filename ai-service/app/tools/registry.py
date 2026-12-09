"""Tool allowlist and executor.

A tool call from the model is only a *proposal*: the name must be on the allowlist, the arguments must
pass validation, and execution happens in .NET (which validates again). TEMPORARY test tool only —
not the final search_products / get_products contract.
"""

from pydantic import BaseModel, ConfigDict, Field, ValidationError

from app.clients.dotnet_client import DotnetToolError, DotnetToolsClient
from app.providers.base import ToolCall, ToolSpec
from app.schemas.skeleton import ToolCallRecord


class LookupTestSkuArgs(BaseModel):
    model_config = ConfigDict(extra="forbid")
    sku: str = Field(min_length=1, max_length=32)


LOOKUP_TEST_SKU = ToolSpec(
    name="lookup_test_sku",
    description=(
        "Returns live price and stock for one TEST catalog SKU (format SKL-###) from the store database. "
        "Call it whenever the user asks about a specific SKU."
    ),
    parameters={
        "type": "object",
        "properties": {"sku": {"type": "string", "description": "Test SKU, e.g. SKL-001"}},
        "required": ["sku"],
    },
)

ALLOWED_TOOLS: dict[str, ToolSpec] = {LOOKUP_TEST_SKU.name: LOOKUP_TEST_SKU}


async def execute_tool(
    call: ToolCall, dotnet: DotnetToolsClient, correlation_id: str
) -> tuple[ToolCallRecord, dict]:
    """Returns (record for the trace, response for the model). Never raises for model mistakes."""
    if call.name not in ALLOWED_TOOLS:
        return _rejected(call, "unknown_tool")

    try:
        args = LookupTestSkuArgs.model_validate(call.args)
    except ValidationError:
        return _rejected(call, "invalid_arguments")

    try:
        result = await dotnet.lookup_sku(args.sku, correlation_id)
    except DotnetToolError as ex:
        record = ToolCallRecord(
            name=call.name, arguments=call.args, status="error", error=ex.code or "tool_failed"
        )
        # The model is told the tool failed — so it cannot present a failure as "not found".
        return record, {"error": "tool_failed"}

    return ToolCallRecord(name=call.name, arguments=call.args, status="ok", result=result), result


def _rejected(call: ToolCall, reason: str) -> tuple[ToolCallRecord, dict]:
    return ToolCallRecord(name=call.name, arguments=call.args, status="rejected", error=reason), {
        "error": reason
    }
