"""G8 F4/F10: a contradiction or a reference to nothing shown ends in a question, never in a search that
bypasses the request (G7 INTENT-034: after a 422 contradiction the model searched "placeholder" with a
condition dropped). Offline: real orchestrator, scripted model, stubbed .NET."""

import pytest

from app.clients.dotnet_client import DotnetToolError
from tests.test_chat_orchestrator import (
    DISPLAYED,
    SEARCH_ARGS,
    ScriptedLlm,
    StubDotnet,
    call,
    final,
    make,
    respond,
    search_result,
    tool_calls,
    turn,
)

BOTH = {"branches": [{"must": [
    {"field": "category", "operator": "in", "values": ["sneakers"], "sourceText": "סניקרס"},
    {"field": "color", "operator": "eq", "values": ["red"], "sourceText": "אדום"},
    {"field": "color", "operator": "eq", "values": ["black"], "sourceText": "שחור כצבע יחיד"},
]}]}  # fmt: skip
ONE_DROPPED = {"branches": [{"must": [
    {"field": "category", "operator": "in", "values": ["sneakers"], "sourceText": "סניקרס"},
]}], "semanticQuery": "סניקרס"}  # fmt: skip
REPAIRED = {"branches": [{"must": [
    {"field": "category", "operator": "in", "values": ["sneakers"], "sourceText": "סניקרס"},
    {"field": "color", "operator": "in", "values": ["red", "black"], "sourceText": "אדום"},
    {"field": "color", "operator": "in", "values": ["red", "black"], "sourceText": "שחור כצבע יחיד"},
]}]}  # fmt: skip


def _contradiction() -> DotnetToolError:
    return DotnetToolError(
        "422", 422, "contradiction", "search.branches[0]", "color cannot equal red and black"
    )


async def test_after_a_contradiction_a_search_that_drops_a_condition_is_not_run_and_the_model_must_ask() -> (
    None
):
    dotnet = StubDotnet(search=[_contradiction(), search_result()])
    question = "ביקשת סניקרס אדומות וגם שחור כצבע יחיד, ושני אלה לא יכולים להתקיים יחד. איזה צבע להשאיר?"
    llm = ScriptedLlm(
        call("search_products", BOTH), call("search_products", ONE_DROPPED, "tu_2"),
        final(respond(question, action="clarify")),
    )  # fmt: skip
    response = await turn(make(llm, dotnet), "סניקרס אדום וגם שחור כצבע יחיד")
    first = llm.received[1][0].response["error"]
    assert first["code"] == "contradiction" and "ask which one to keep" in first["message"]
    second = llm.received[2][0].response
    assert second["status"] == "error" and second["error"]["code"] == "contradiction_unresolved"
    assert "אדום" in second["error"]["message"] and "שחור כצבע יחיד" in second["error"]["message"]
    assert tool_calls(dotnet) == ["prepare", "search"]  # only the first call; the bypass never reached .NET
    assert response.reply_kind == "clarify" and response.products == []


async def test_after_a_contradiction_a_repair_that_keeps_every_condition_is_run() -> None:
    """Negative: a condition the model mapped wrongly may be fixed when everything the customer said stays."""
    dotnet = StubDotnet(search=[_contradiction(), search_result()])
    llm = ScriptedLlm(call("search_products", BOTH), call("search_products", REPAIRED, "tu_2"), final())
    response = await turn(make(llm, dotnet), "סניקרס אדום וגם שחור כצבע יחיד")
    assert [t.status for t in response.trace.tool_calls] == ["rejected", "ok"]


@pytest.mark.parametrize("query", ["placeholder", "  ", "...", "N/A", "123"])
async def test_a_semantic_query_without_meaning_is_an_invalid_call_never_a_search(query: str) -> None:
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(
        call("search_products", SEARCH_ARGS | {"semanticQuery": query}),
        call("search_products", SEARCH_ARGS, "tu_2"),
        final(),
    )
    await turn(make(llm, dotnet))
    error = llm.received[1][0].response
    assert error["status"] == "validation_error" and error["error"]["code"] == "invalid_semantic_query"
    assert tool_calls(dotnet) == ["prepare", "search"]  # only the call without the filler ran


async def test_a_semantic_query_in_the_customers_words_is_sent() -> None:
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(call("search_products", SEARCH_ARGS | {"semanticQuery": "נוחות ליום ארוך"}), final())
    response = await turn(make(llm, dotnet))
    assert [t.status for t in response.trace.tool_calls] == ["ok"]


async def test_the_second_when_only_one_was_shown_is_a_question_not_a_search() -> None:
    """F10: "השני" with one product on screen resolves to nothing; the model is told to ask, not search."""
    dotnet = StubDotnet()
    llm = ScriptedLlm(
        call("get_products", {"references": [{"kind": "position", "value": "2"}], "questionKind": "details"}),
        final(respond("הצגתי עד עכשיו מוצר אחד. לאיזה מוצר הכוונה?", action="clarify")),
    )
    response = await turn(make(llm, dotnet), "ספר לי על השני", displayed_products=DISPLAYED[:1])
    error = llm.received[1][0].response
    assert error["error"]["code"] == "ambiguous_reference" and error["error"]["recoverable"] is False
    assert "Ask the customer" in error["error"]["message"] and dotnet.calls == []
    assert response.reply_kind == "clarify"


@pytest.mark.parametrize("query", ["מחיר בסביבות 200 שקלים", "תיק עד 200 ₪", "בתקציב נמוך"])
async def test_a_price_written_into_the_semantic_query_is_sent_back_to_the_price_field(query: str) -> None:
    """F5 (G7 INTENT-027): a price ranked by meaning is never checked as a number."""
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(
        call("search_products", SEARCH_ARGS | {"semanticQuery": query}),
        call("search_products", SEARCH_ARGS, "tu_2"),
        final(),
    )
    await turn(make(llm, dotnet))
    error = llm.received[1][0].response["error"]
    assert error["code"] == "invalid_semantic_query" and "effective_price" in error["message"]


@pytest.mark.parametrize("query", ["תיק למחשב 15 אינץ'", "נעל שנראית יקרה לאירוע ערב"])
async def test_numbers_and_style_words_stay_in_the_semantic_query(query: str) -> None:
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(call("search_products", SEARCH_ARGS | {"semanticQuery": query}), final())
    response = await turn(make(llm, dotnet))
    assert [t.status for t in response.trace.tool_calls] == ["ok"]


def test_the_prompt_turns_an_approximate_price_into_a_documented_range_not_a_preference() -> None:
    from app.chat.prompt import _RULES

    assert "gte\n     0.8×X and lte 1.2×X" in _RULES or "0.8×X and lte 1.2×X" in _RULES.replace(
        "\n     ", " "
    )
    assert '"בערך")' not in _RULES  # no longer listed as a mere wish
