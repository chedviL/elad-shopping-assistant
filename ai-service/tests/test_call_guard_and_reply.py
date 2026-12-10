"""Request budget, repeated-call guard and the neutral reply contract (offline)."""

import pytest

from app.orchestration.call_guard import DUPLICATE_RESULT, BudgetExceededError, CallGuard
from app.orchestration.reply import REPLY_SCHEMA, Reply, parse_reply
from app.providers.anthropic_provider import AnthropicLlm
from app.providers.base import ToolCall, ToolSpec
from tests.test_anthropic_provider import SCHEMA, FakeClient, block, message


def test_llm_call_budget_is_a_hard_cap():
    guard = CallGuard(max_llm_calls=2, max_tool_calls=5)
    guard.before_llm_call()
    guard.before_llm_call()
    with pytest.raises(BudgetExceededError):
        guard.before_llm_call()


def test_an_identical_repeated_tool_call_is_not_executed_again():
    guard = CallGuard(max_llm_calls=4, max_tool_calls=4)
    first = ToolCall("search_products", {"branches": [{"must": [1]}], "a": 1})
    same_args_other_order = ToolCall("search_products", {"a": 1, "branches": [{"must": [1]}]})
    assert guard.admit_tool_call(first) is None
    assert guard.admit_tool_call(same_args_other_order) == DUPLICATE_RESULT
    assert guard.admit_tool_call(ToolCall("search_products", {"a": 2})) is None  # a real change is allowed
    assert guard.tool_calls == 2


def test_tool_budget_is_reported_to_the_model_not_silently_dropped():
    guard = CallGuard(max_llm_calls=4, max_tool_calls=1)
    assert guard.admit_tool_call(ToolCall("t", {"x": 1})) is None
    assert guard.admit_tool_call(ToolCall("t", {"x": 2}))["status"] == "budget_exhausted"


def test_reply_parsing_accepts_only_the_agreed_frame_with_free_text():
    text = "מצאתי 3 תיקים שחורים מעור עד 300 ₪.\nהראשון..."
    assert parse_reply(f'{{"action": "respond", "text": {text!r}}}'.replace("'", '"')) == Reply("respond", text)
    assert parse_reply('```json\n{"action": "clarify", "text": "לבן או לבנות?"}\n```') == Reply("clarify", "לבן או לבנות?")
    assert parse_reply("מצאתי 3 תיקים") is None  # free text without the frame
    assert parse_reply('{"action": "buy", "text": "x"}') is None
    assert parse_reply('{"action": "respond", "text": "x", "extra": 1}') is None


async def test_anthropic_enforces_the_reply_schema_and_one_tool_call_per_turn():
    client = FakeClient(message([block("text", text='{"action":"respond","text":"שלום"}')]))
    llm = AnthropicLlm("k", "m", client=client)
    turn = await llm.start(
        system="S", user_message="היי", tools=[ToolSpec("search_products", "d", SCHEMA)], response_schema=REPLY_SCHEMA
    ).next()
    request = client.requests[0]
    assert request["output_config"]["format"] == {"type": "json_schema", "schema": REPLY_SCHEMA}
    assert request["tool_choice"] == {"type": "auto", "disable_parallel_tool_use": True}
    assert parse_reply(turn.text) == Reply("respond", "שלום")


async def test_without_a_reply_schema_no_format_is_sent():
    client = FakeClient(message([block("text", text="x")]))
    await AnthropicLlm("k", "m", client=client).start(system="S", user_message="x", tools=[]).next()
    assert "format" not in client.requests[0]["output_config"] and "tool_choice" not in client.requests[0]
