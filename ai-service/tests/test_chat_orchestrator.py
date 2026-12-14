"""Chat turn orchestration (G4/G5), offline: a scripted model and a stubbed .NET client.

The real model and the real .NET tools are exercised by evals/g4_chat (live); these tests pin the control logic:
validation before any call, typed errors back to the model, budgets, deadline, fallbacks and reference resolution.
"""

import asyncio
import json
from typing import Any

import pytest

from app.chat.catalog import CatalogSchemaCache, render
from app.chat.orchestrator import FALLBACK_TEXT, TECHNICAL_TEXT, ChatOrchestrator
from app.chat.schemas import ChatRequest, DisplayedProduct
from app.clients.dotnet_client import DotnetToolError
from app.core.config import Settings
from app.providers.base import LlmTurn, LlmUsage, ProviderError, ToolCall, ToolResult

SNAPSHOT = {
    "schemaVersion": "schema-1",
    "categories": [
        {"code": "shoes", "parentCode": None, "nameHe": "נעליים", "sizeSystems": ["footwear_eu"], "attributeKeys": ["brand"]},
        {"code": "sneakers", "parentCode": "shoes", "nameHe": "סניקרס", "sizeSystems": ["footwear_eu"],
         "attributeKeys": ["brand", "cushioning"]},
    ],
    "colors": [{"code": "white", "nameHe": "לבן", "family": "white"}],
    "sizeSystems": [{"system": "footwear_eu", "labels": ["38", "39"]}],
    "attributes": [{"key": "cushioning", "labelHe": "ריפוד", "dataType": "enum", "unit": None,
                    "allowedValues": [{"value": "high", "labelHe": "גבוה"}], "synonyms": [], "filterable": True}],
    "capabilities": [],
}  # fmt: skip

SEARCH_ARGS = {
    "branches": [{"must": [
        {"field": "category", "operator": "in", "values": ["sneakers"], "sourceText": "סניקרס"},
        {"field": "effective_price", "operator": "lte", "values": ["300"], "sourceText": "עד 300"},
    ]}]
}  # fmt: skip
REPLY = json.dumps(
    {
        "action": "answer",
        "recommendations": [{"product": "c1", "variant": "c1.v1"}],
        "segments": [{"id": "s1", "text": "מצאתי סניקרס לבן ב-{{c1.v1.price}}."}],
        "claims": [{"segment": "s1", "surface": "ב-{{c1.v1.price}}", "kind": "commercial_fact", "subjects": ["c1"],
                    "facts": ["c1.v1.price"], "evidence": [], "op": "value", "operands": ["c1.v1.price"],
                    "scope": "explicit_items"}],
    },
    ensure_ascii=False,
)  # fmt: skip


def respond(text: str, action: str = "respond", conversational: str = "none") -> str:
    return json.dumps({"action": action, "conversational": conversational, "recommendations": [],
                       "segments": [{"id": "s1", "text": text}], "claims": []}, ensure_ascii=False)  # fmt: skip


def search_result(
    status: str = "success", *, text_pending: bool = False, effective: dict | None = None
) -> dict:
    req = {
        "requirementId": "r1", "scope": "product", "key": "category", "operator": "in",
        "value": {"kind": "codes", "value": ["sneakers"]}, "importance": "must",
        "source": {"messageId": "m-current", "quote": "סניקרס", "origin": "user"}, "evidencePolicy": "structured",
    }  # fmt: skip
    candidate = {
        "productId": "11", "productSlug": "court-sneaker", "nameHe": "סניקרס מגרש", "primaryCategoryCode": "sneakers",
        "matchClass": "text_pending" if text_pending else "structured_pass", "productVersion": "p1",
        "matchingVariantCount": 1, "matchingVariantsTruncated": False,
        "matchingVariants": [{"variantId": "101", "sku": "SNK-WHT-38", "colorCode": "white", "colorNameHe": "לבן",
                              "size": {"system": "footwear_eu", "label": "38"}, "price": "359.90",
                              "salePrice": "279.90", "effectivePrice": "279.90", "stockQuantity": 3, "isActive": True,
                              "availability": "available", "matchedBranchIds": ["b1"], "variantVersion": "v1"}],
        "representativeVariantId": "101",
        "requirementMatches": [{"branchId": "b1", "requirementId": "r1", "productId": "11", "variantId": "101",
                                "status": "verified", "reason": "category"}],
        "facts": [], "rank": 1, "preferencesMatched": 0, "descriptionHe": "סניקרס עור לבנות ליום יום.",
        "ranking": {"basis": "structured", "semanticStatus": "not_requested", "semanticDistance": None,
                    "semanticComponent": None, "preferenceComponent": None, "score": None},
    }  # fmt: skip
    candidates = [] if status == "no_matches" else [candidate]
    return {
        "status": status,
        "retrievalMode": "structured",
        "coverage": {
            "structuredEligibleProducts": len(candidates), "semanticRequested": False, "semanticAvailable": False,
            "retrievedEligibleProducts": len(candidates), "hasMoreEligibleCandidates": False,
            "allEligibleCandidatesRetrieved": True,
            "textAssessmentComplete": not text_pending,
        },
        "warnings": ["text_requirements_not_assessed"] if text_pending else [],
        "normalizedIntent": {"branches": [{"branchId": "b1", "requirements": [req]}], "preferences": [],
                             "semanticQuery": None},
        "candidates": candidates,
        "effectiveArguments": effective or {**SEARCH_ARGS, "preferences": None, "semanticQuery": None},
    }  # fmt: skip


class StubDotnet:
    """Records every call; responses are queued per method (an Exception in the queue is raised)."""

    def __init__(self, **responses: list[Any]) -> None:
        self.responses = {k: list(v) for k, v in responses.items()}
        self.calls: list[tuple[str, dict]] = []
        self.schema_calls = 0

    async def catalog_schema(self, cid: str) -> dict:
        self.schema_calls += 1
        return {**SNAPSHOT, "schemaVersion": f"schema-{self.schema_calls}"}

    async def _next(self, name: str, body: dict) -> dict:
        self.calls.append((name, body))
        item = self.responses[name].pop(0)
        if isinstance(item, Exception):
            raise item
        return item

    async def prepare_search(self, body: dict, cid: str) -> dict:
        self.calls.append(("prepare", body))
        return {"semanticQueries": [], "embeddingSpace": {"model": "m", "dimensions": 8, "profile": "p"}}

    async def search(self, body: dict, cid: str) -> dict:
        return await self._next("search", body)

    async def get_products(self, body: dict, cid: str) -> dict:
        return await self._next("get", body)

    async def finalize(self, body: dict, cid: str) -> dict:
        """Default: everything still live and unchanged (a queued response or exception overrides it)."""
        if self.responses.get("finalize"):
            return await self._next("finalize", body)
        self.calls.append(("finalize", body))
        return {
            "items": [{"ref": i["ref"], "status": "eligible", "branchIds": ["b1"], "qualified": True}
                      for i in body["items"]],
            "values": [{"ref": v["ref"], "status": "current", "value": v.get("expected"),
                        "displayValue": f"{v.get('expected')} ₪" if v["field"] != "stock_quantity"
                        else v.get("expected")} for v in body["values"]],
            "predicates": [{"id": p["id"], "verdict": "verified"} for p in body["predicates"]],
        }  # fmt: skip


class Auditor:
    """The audit conversation (a start() without tools): passes unless a report is queued."""

    def __init__(self, llm: "ScriptedLlm", message: str) -> None:
        self.llm, self.message = llm, message

    async def next(self, tool_results=None, *, allow_tools: bool = True, note: str | None = None) -> LlmTurn:
        self.llm.audit_messages.append(self.message)
        if self.llm.audits:
            item = self.llm.audits.pop(0)
            if isinstance(item, Exception):
                raise item
            return LlmTurn(text=item, usage=LlmUsage(prompt_tokens=2000, output_tokens=80))
        ids = [s["id"] for s in json.loads(self.message)["draft"]["segments"]]
        report = {"verdict": "pass", "reviewedSegmentIds": ids, "findings": []}
        return LlmTurn(text=json.dumps(report), usage=LlmUsage(prompt_tokens=2000, output_tokens=40))


class ScriptedLlm:
    """Each entry: an LlmTurn, a ProviderError to raise, or a float = sleep seconds (to test the deadline).
    Audit calls (start() without tools) are answered from `audits` (default: pass)."""

    name, model = "scripted", "scripted-1"

    def __init__(self, *script: Any, audits: list[Any] | None = None) -> None:
        self.script = list(script)
        self.audits = list(audits or [])
        self.audit_messages: list[str] = []
        self.received: list[list[ToolResult] | None] = []
        self.notes: list[str | None] = []
        self.started: dict | None = None

    def start(self, *, system: str, user_message: str, tools, response_schema=None):
        if not tools:
            return Auditor(self, user_message)
        self.started = {"system": system, "user": user_message, "tools": [t.name for t in tools]}
        return self

    async def next(self, tool_results=None, *, allow_tools: bool = True, note: str | None = None) -> LlmTurn:
        self.received.append(tool_results)
        self.notes.append(note)
        item = self.script.pop(0)
        if isinstance(item, Exception):
            raise item
        if isinstance(item, float):
            await asyncio.sleep(item)
            return LlmTurn(text=REPLY)
        return item


class Embedder:
    name, model, dimensions, profile = "fake", "m", 8, "p"

    async def embed_query(self, text: str) -> list[float]:
        return [0.1] * 8


def sent_to(dotnet: StubDotnet) -> dict:
    """The last tool request (search / get), not the final recheck of the answer."""
    return next(body for name, body in reversed(dotnet.calls) if name in ("search", "get"))


def tool_calls(dotnet: StubDotnet) -> list[str]:
    return [name for name, _ in dotnet.calls if name != "finalize"]


def call(name: str, args: dict, cid: str = "tu_1") -> LlmTurn:
    return LlmTurn(text=None, tool_calls=[ToolCall(name=name, args=args, id=cid)],
                   usage=LlmUsage(prompt_tokens=1000, output_tokens=100, cache_read_tokens=800, cache_write_tokens=0))  # fmt: skip


def final(text: str = REPLY) -> LlmTurn:
    return LlmTurn(text=text, usage=LlmUsage(prompt_tokens=1200, output_tokens=50))


def make(llm: ScriptedLlm, dotnet: StubDotnet, **overrides: Any) -> ChatOrchestrator:
    settings = Settings(ai_provider="fake", **overrides)  # type: ignore[call-arg]
    return ChatOrchestrator(settings, llm, Embedder(), dotnet, CatalogSchemaCache(dotnet))  # type: ignore[arg-type]


async def turn(orchestrator: ChatOrchestrator, message: str = "סניקרס עד 300", **kw: Any):
    return await orchestrator.handle(ChatRequest(message=message, **kw), "corr-1")


# ------------------------------------------------------------------------------------------------ happy path


async def test_search_then_answer_uses_the_real_result_and_returns_the_new_active_search() -> None:
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(call("search_products", SEARCH_ARGS), final())
    response = await turn(make(llm, dotnet))

    assert response.reply_kind == "answer" and response.verification == "verified"
    assert llm.started["tools"] == ["search_products", "refine_search", "get_products"]
    assert "sneakers: סניקרס" in llm.started["system"]  # the live Registry is in the prompt
    sent = sent_to(dotnet)
    assert sent["search"] == SEARCH_ARGS and sent["schemaVersion"] == "schema-1" and sent["limit"] == 5
    assert sent["originalMessage"] == "סניקרס עד 300" and sent["toolCallId"] == "tu_1"
    view = llm.received[1][0].response  # what the model got back: compact facts with request-local refs
    assert view["products"][0] == {
        "ref": "c1", "name": "סניקרס מגרש", "category": "sneakers", "matchClass": "structured_pass",
        "matchingVariantCount": 1, "description": "סניקרס עור לבנות ליום יום.",
        "variants": [{"ref": "c1.v1", "color": "לבן", "size": "38", "price": "279.90", "regularPrice": "359.90",
                      "onSale": True, "stock": 3}],
    }  # fmt: skip
    assert "11" not in str(view["products"])  # no raw database ids for the model
    assert response.products[0].product_id == "11" and response.products[0].effective_price == "279.90"
    assert response.displayed_list == "replace"  # a newly shown search list becomes the reference list
    assert {"checks", "finalize", "audit"} <= set(response.trace.grounding["timingsMs"])  # per-stage timing
    assert (
        response.active_search == SEARCH_ARGS
    )  # nulls stripped, kept by the caller as the next activeSearch
    assert response.trace.stop_reason == "final" and len(response.trace.llm_calls) == 3  # plan, draft, audit
    assert response.text == "מצאתי סניקרס לבן ב-279.90 ₪."  # the value comes from .NET finalize
    finalize = next(body for name, body in dotnet.calls if name == "finalize")
    assert finalize["items"] == [{"ref": "c1", "productId": "11", "variantId": "101"}]
    assert finalize["search"] == response.active_search | {"preferences": None, "semanticQuery": None}


async def test_greeting_needs_no_tool_and_no_database_call() -> None:
    dotnet = StubDotnet()
    llm = ScriptedLlm(final(respond("שלום! במה אפשר לעזור?", conversational="greeting")))
    response = await turn(make(llm, dotnet), "שלום")
    assert response.reply_kind == "respond" and dotnet.calls == [] and response.products == []
    assert response.verification == "not_required" and llm.audit_messages == []  # a store template, no audit
    assert response.text.startswith("שלום! אני היועץ לקניות של החנות")
    assert len(response.trace.llm_calls) == 1 and response.displayed_list == "keep"


@pytest.mark.parametrize(
    "text",
    ["המשלוח אצלנו חינם לכל הארץ.", "אפשר להחזיר כל פריט תוך 30 יום.", "יש לנו מגוון גדול של תיקים.",
     "זה עולה פחות ממה שחשבת.", "כל הפריטים נתפרים בעבודת יד.", "באיזו מידה?"],
)  # fmt: skip
async def test_a_conversational_reply_written_by_the_model_goes_to_the_audit(text: str) -> None:
    """The critic is skipped only for a fixed store template; any free text, with or without store words."""
    dotnet = StubDotnet()
    llm = ScriptedLlm(final(respond(text)))
    await turn(make(llm, dotnet), "שאלה")
    assert len(llm.audit_messages) == 1 and dotnet.calls == []


async def test_a_thank_you_keeps_the_active_search_and_the_list_the_customer_can_refer_to() -> None:
    dotnet = StubDotnet()
    llm = ScriptedLlm(final(respond("בשמחה!", conversational="thanks")))
    response = await turn(make(llm, dotnet), "תודה", active_search=SEARCH_ARGS, displayed_products=DISPLAYED)
    assert dotnet.calls == [] and len(response.trace.llm_calls) == 1 and llm.audit_messages == []
    assert response.active_search == SEARCH_ARGS and response.displayed_list == "keep"


# ------------------------------------------------------------------------------------------------ validation


async def test_invalid_arguments_never_reach_dotnet_and_the_model_gets_one_typed_error() -> None:
    bad = {"branches": [{"must": [{"field": "color", "operator": "eq", "values": ["white"]}]}], "sql": "x"}
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(call("search_products", bad), call("search_products", SEARCH_ARGS, "tu_2"), final())
    response = await turn(make(llm, dotnet))

    error = llm.received[1][0].response
    assert error["status"] == "validation_error" and error["error"]["code"] == "invalid_arguments"
    assert "sourceText" in error["error"]["message"] and "sql" in error["error"]["message"]
    assert tool_calls(dotnet) == ["prepare", "search"]  # only the corrected call ran
    assert [t.status for t in response.trace.tool_calls] == ["rejected", "ok"]


async def test_business_validation_error_from_dotnet_goes_back_to_the_model_with_code_and_path() -> None:
    rejected = DotnetToolError(
        "422", 422, "unknown_code", "search.branches[0].must[0].values[0]", "Unknown category"
    )
    dotnet = StubDotnet(search=[rejected, search_result()])
    llm = ScriptedLlm(
        call("search_products", SEARCH_ARGS), call("search_products", SEARCH_ARGS, "tu_2"), final()
    )
    await turn(make(llm, dotnet))
    error = llm.received[1][0].response["error"]
    assert error == {"code": "unknown_code", "message": "Unknown category", "recoverable": True,
                     "path": "search.branches[0].must[0].values[0]"}  # fmt: skip


async def test_contradictory_conditions_end_in_a_natural_question_not_an_error() -> None:
    """Product decision S3: the internal 422 stays; the customer gets the model's plain explanation."""
    rejected = DotnetToolError(
        "422", 422, "contradiction", "search.branches[0]", "color eq black and eq white"
    )
    dotnet = StubDotnet(search=[rejected])
    question = "ביקשת גם שחור וגם לבן לאותו פריט. איזה מהם להשאיר?"
    llm = ScriptedLlm(call("search_products", SEARCH_ARGS), final(respond(question, action="clarify")))
    response = await turn(make(llm, dotnet), "תיק שחור לבן")
    assert llm.received[1][0].response["error"]["code"] == "contradiction"
    assert llm.received[1][0].response["error"]["recoverable"] is True
    assert response.reply_kind == "clarify" and response.text == question and response.products == []
    assert "If the store answers that conditions contradict" in llm.started["system"]


async def test_unknown_tool_is_rejected_without_execution() -> None:
    dotnet = StubDotnet()
    llm = ScriptedLlm(call("run_sql", {"q": "select 1"}), final())
    await turn(make(llm, dotnet))
    assert llm.received[1][0].response["error"]["code"] == "unknown_tool" and dotnet.calls == []


# ------------------------------------------------------------------------------------------------ failures


async def test_dotnet_technical_failure_ends_the_turn_without_products_and_without_another_model_call() -> (
    None
):
    dotnet = StubDotnet(search=[DotnetToolError(".NET unreachable")])
    llm = ScriptedLlm(call("search_products", SEARCH_ARGS), final())
    response = await turn(make(llm, dotnet))
    assert response.reply_kind == "technical_error" and response.text == TECHNICAL_TEXT
    assert response.products == [] and response.result_status is None
    assert len(llm.received) == 1  # never "no results": the model is not asked to explain a failure


async def test_provider_failure_on_the_first_call_is_a_technical_answer() -> None:
    llm = ScriptedLlm(ProviderError("quota", code="quota_exceeded"))
    response = await turn(make(llm, StubDotnet()))
    assert response.reply_kind == "technical_error" and response.trace.stop_reason == "llm_quota_exceeded"


async def test_provider_failure_after_a_verified_search_returns_labelled_structured_results() -> None:
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(call("search_products", SEARCH_ARGS), ProviderError("down", code="unavailable"))
    response = await turn(make(llm, dotnet))
    assert response.reply_kind == "fallback" and response.result_status == "incomplete_search"
    assert "זה המוצר שמצאתי לפי “סניקרס”" in response.text
    # The product is shown once, as its card with the live price; the text does not repeat its details.
    assert response.products[0].effective_price == "279.90" and "279.90" not in response.text
    assert "ייתכן שהוא לא מתאים לו" in response.text  # the unsearched part of the request is named
    assert response.verification == "fallback"
    assert response.products[0].product_id == "11"


async def test_fallback_never_shows_products_when_a_text_requirement_is_pending() -> None:
    dotnet = StubDotnet(search=[search_result(text_pending=True)])
    llm = ScriptedLlm(call("search_products", SEARCH_ARGS), ProviderError("down", code="unavailable"))
    response = await turn(make(llm, dotnet))
    # G5-F8 / review C6: no products, and an honest sentence about what could not be verified — not a
    # generic "something went wrong".
    assert response.products == [] and response.text != FALLBACK_TEXT
    assert "לא הצלחתי לאמת" in response.text and "לא אציג אותם כהתאמה" in response.text


async def test_a_reply_outside_the_frame_is_never_shown_as_an_answer() -> None:
    response = await turn(make(ScriptedLlm(final("סתם טקסט חופשי")), StubDotnet()))
    assert (
        response.reply_kind == "fallback" and response.trace.stop_reason == "fallback:invalid_draft:not_json"
    )


async def test_a_product_answer_written_without_any_tool_result_gets_one_correction_then_uses_the_tool() -> (
    None
):
    """Deployed finding: after a no-match turn the model answered about products without calling a tool."""
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(final(), call("search_products", SEARCH_ARGS), final())
    response = await turn(make(llm, dotnet))
    assert llm.notes[0] is None and llm.notes[1] and "tool" in llm.notes[1]  # the correction, sent once
    assert llm.received[1] is None  # the note is a new user message, not a fake tool result
    assert response.reply_kind == "answer" and response.verification == "verified"
    assert (
        response.trace.corrections == ["answer_without_tool_result"] and response.trace.stop_reason == "final"
    )


async def test_a_second_product_answer_without_a_tool_still_ends_in_the_safe_fallback() -> None:
    llm = ScriptedLlm(final(), final())
    response = await turn(make(llm, StubDotnet()))
    assert [n is not None for n in llm.notes] == [False, True]  # corrected once, never looped
    assert response.reply_kind != "answer" and response.products == []
    assert "answer_without_tool_result" in response.trace.stop_reason


@pytest.mark.parametrize("action", ["respond", "clarify"])
async def test_a_reply_that_states_no_store_facts_is_not_corrected(action: str) -> None:
    llm = ScriptedLlm(final(respond("באיזו מידה?", action=action)))
    response = await turn(make(llm, StubDotnet()), "מעיל")
    assert llm.notes == [None] and response.trace.corrections == []


async def test_empty_turn_from_the_provider_is_a_fallback() -> None:
    response = await turn(make(ScriptedLlm(LlmTurn(text=None, finish_reason="refusal")), StubDotnet()))
    assert response.reply_kind == "fallback" and response.trace.stop_reason == "fallback:invalid_draft:empty"


async def test_embedding_failure_keeps_the_structured_search() -> None:
    class Down(Embedder):
        async def embed_query(self, text: str) -> list[float]:
            raise ProviderError("down", code="unavailable")

    class SemanticDotnet(StubDotnet):
        async def prepare_search(self, body: dict, cid: str) -> dict:
            return {"semanticQueries": [{"queryKey": "q-1", "text": "נוחות"}],
                    "embeddingSpace": {"model": "m", "dimensions": 8, "profile": "p"}}  # fmt: skip

    dotnet = SemanticDotnet(search=[search_result()])
    settings = Settings(ai_provider="fake")  # type: ignore[call-arg]
    orchestrator = ChatOrchestrator(settings, ScriptedLlm(call("search_products", SEARCH_ARGS), final()), Down(),
                                    dotnet, CatalogSchemaCache(dotnet))  # type: ignore[arg-type]  # fmt: skip
    response = await turn(orchestrator)
    assert response.trace.tool_calls[0].semantic_error == "unavailable"
    assert "queryEmbeddings" not in sent_to(dotnet)  # searched without a vector, never with a guessed one


async def test_stale_schema_refreshes_the_registry_once_and_retries() -> None:
    dotnet = StubDotnet(search=[DotnetToolError("409", 409, "schema_mismatch"), search_result()])
    response = await turn(make(ScriptedLlm(call("search_products", SEARCH_ARGS), final()), dotnet))
    assert response.reply_kind == "answer" and dotnet.schema_calls == 2
    assert sent_to(dotnet)["schemaVersion"] == "schema-2"


# ------------------------------------------------------------------------------------------------ budgets


async def test_a_repeated_identical_call_is_not_executed_again() -> None:
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(
        call("search_products", SEARCH_ARGS), call("search_products", SEARCH_ARGS, "tu_2"), final()
    )
    await turn(make(llm, dotnet))
    assert llm.received[2][0].response["status"] == "duplicate_call"
    assert tool_calls(dotnet).count("search") == 1


async def test_a_model_that_keeps_calling_tools_is_stopped_by_the_round_limit() -> None:
    other = {
        "branches": [
            {"must": [{"field": "category", "operator": "in", "values": ["shoes"], "sourceText": "x"}]}
        ]
    }
    third = {"branches": [{"must": []}]}
    dotnet = StubDotnet(search=[search_result(), search_result()])
    llm = ScriptedLlm(call("search_products", SEARCH_ARGS), call("search_products", other, "b"),
                      call("search_products", third, "c"), final())  # fmt: skip
    response = await turn(make(llm, dotnet))
    assert response.trace.stop_reason == "fallback:tool_round_limit" and response.reply_kind == "fallback"
    assert len(llm.received) == 3 and tool_calls(dotnet).count("search") == 2


async def test_deadline_stops_a_slow_model_call() -> None:
    llm = ScriptedLlm(0.5)
    response = await turn(make(llm, StubDotnet(), chat_deadline_seconds=1.2, chat_llm_timeout_seconds=0.2))
    assert response.reply_kind == "technical_error" and response.trace.llm_calls[0].outcome == "error:timeout"


# ------------------------------------------------------------------------------------------------ refine / get


DISPLAYED = [
    DisplayedProduct(position=1, ref="d1", product_id="11", variant_id="101", name_he="סניקרס מגרש"),
    DisplayedProduct(position=2, ref="d2", product_id="12", variant_id="201", name_he="סניקרס רשת"),
]


async def test_refine_without_an_active_search_is_rejected_and_with_one_sends_it() -> None:
    refine = {"changes": [{"operation": "replace", "field": "effective_price", "sourceText": "עד 250",
                           "clauses": [{"field": "effective_price", "operator": "lte", "values": ["250"],
                                        "sourceText": "עד 250"}]}]}  # fmt: skip
    llm = ScriptedLlm(call("refine_search", refine), final())
    await turn(make(llm, StubDotnet()), "בעצם עד 250")
    assert llm.received[1][0].response["error"]["code"] == "no_active_search"

    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(call("refine_search", refine), final())
    await turn(make(llm, dotnet), "בעצם עד 250", active_search=SEARCH_ARGS)
    sent = sent_to(dotnet)
    assert sent["activeSearch"] == SEARCH_ARGS and sent["refine"] == refine and "search" not in sent
    assert '"activeSearch"' in llm.started["user"]  # the model sees the active search as trusted context


async def test_get_products_resolves_a_position_from_the_trusted_displayed_list() -> None:
    item = {"productId": "12", "productSlug": "mesh", "nameHe": "סניקרס רשת", "descriptionHe": "ד", "primaryCategoryCode":
            "sneakers", "availability": "available", "variantCount": 1, "variantsTruncated": False,
            "variants": [{"variantId": "201", "sku": "SNK-MSH-39", "colorCode": "white", "colorNameHe": "לבן",
                          "size": {"system": "footwear_eu", "label": "39"}, "price": "199.90", "salePrice": None,
                          "effectivePrice": "199.90", "stockQuantity": 2, "isActive": True,
                          "availability": "available", "matchedBranchIds": [], "variantVersion": "v2"}],
            "facts": []}  # fmt: skip
    dotnet = StubDotnet(get=[{"status": "success", "items": [item], "warnings": []}])
    llm = ScriptedLlm(call("get_products", {"references": [{"kind": "position", "value": "2"}],
                                            "questionKind": "details"}), final())  # fmt: skip
    response = await turn(make(llm, dotnet), "ספר לי על השני", displayed_products=DISPLAYED)
    sent = sent_to(dotnet)
    assert sent["resolvedReferences"] == [{"productId": "12", "variantId": "201", "sourceMessageId": None,
                                           "position": 2, "origin": "presented"}]  # fmt: skip
    assert "productId" not in llm.started["user"]  # the model sees positions and refs, not ids
    assert response.products[0].product_id == "12"
    assert response.displayed_list == "keep"  # details of one product never replace "the second one"


async def test_cheaper_than_a_shown_product_sends_the_trusted_reference_and_keeps_the_active_search() -> None:
    cheaper = {"changes": [], "reference": {"kind": "position", "value": "2"}, "relativePrice": "cheaper",
               "relativePriceSource": "זול יותר מהשני"}  # fmt: skip
    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(call("refine_search", cheaper), final())
    await turn(
        make(llm, dotnet), "יש משהו זול יותר מהשני?", active_search=SEARCH_ARGS, displayed_products=DISPLAYED
    )
    sent = sent_to(dotnet)
    assert sent["relativeTo"] == {"productId": "12", "variantId": "201", "sourceMessageId": None, "position": 2,
                                  "origin": "presented"}  # fmt: skip
    assert sent["activeSearch"] == SEARCH_ARGS and sent["refine"]["relativePrice"] == "cheaper"

    unknown = {**cheaper, "reference": {"kind": "position", "value": "7"}}
    dotnet = StubDotnet()
    llm = ScriptedLlm(call("refine_search", unknown), final())
    await turn(make(llm, dotnet), "זול יותר מהשביעי", active_search=SEARCH_ARGS, displayed_products=DISPLAYED)
    assert llm.received[1][0].response["error"]["code"] == "ambiguous_reference" and dotnet.calls == []


async def test_a_reference_that_matches_nothing_shown_is_not_guessed() -> None:
    dotnet = StubDotnet()
    llm = ScriptedLlm(call("get_products", {"references": [{"kind": "position", "value": "7"}],
                                            "questionKind": "details"}), final())  # fmt: skip
    await turn(make(llm, dotnet), "השביעי", displayed_products=DISPLAYED)
    assert llm.received[1][0].response["error"]["code"] == "ambiguous_reference" and dotnet.calls == []


@pytest.mark.parametrize(
    ("kind", "value", "expected"), [("previous_ref", "d1", "11"), ("previous_ref", "zz", None)]
)
async def test_previous_ref_resolves_only_refs_issued_by_the_server(
    kind: str, value: str, expected: str | None
):
    from app.chat.projection import RefBook

    bound = RefBook(DISPLAYED).resolve(kind, value)
    assert (bound.product_id if bound else None) == expected


def test_catalog_context_lists_only_own_attributes_of_a_sub_category() -> None:
    text = render(SNAPSHOT)
    assert "- shoes: נעליים  [sizes: footwear_eu; attributes: brand]" in text
    assert "  - sneakers: סניקרס  [attributes: cushioning]" in text


async def test_after_a_successful_result_the_model_must_answer_and_after_an_error_it_may_repair() -> None:
    class Recording(ScriptedLlm):
        def __init__(self, *script: Any) -> None:
            super().__init__(*script)
            self.allow: list[bool] = []

        async def next(
            self, tool_results=None, *, allow_tools: bool = True, note: str | None = None
        ) -> LlmTurn:
            self.allow.append(allow_tools)
            return await super().next(tool_results)

    bad = {"branches": [{"must": [{"field": "color", "operator": "eq", "values": ["white"]}]}]}
    llm = Recording(call("search_products", bad), call("search_products", SEARCH_ARGS, "tu_2"), final())
    await turn(make(llm, StubDotnet(search=[search_result()])))
    assert llm.allow == [
        True,
        True,
        False,
    ]  # first call; repair allowed after the error; answer after success


async def test_earlier_customer_messages_go_to_dotnet_as_context_for_the_source_check() -> None:
    from app.chat.schemas import RecentMessage

    dotnet = StubDotnet(search=[search_result()])
    llm = ScriptedLlm(call("search_products", SEARCH_ARGS), final())
    recent = [RecentMessage(role="user", text="סניקרס עד 300", message_id="m1"),
              RecentMessage(role="assistant", text="בצבע לבן או לבנות?")]  # fmt: skip
    await turn(make(llm, dotnet), "התכוונתי לצבע לבן", recent_messages=recent)
    assert sent_to(dotnet)["contextMessages"] == [{"messageId": "m1", "text": "סניקרס עד 300"}]  # user only


async def test_a_technical_tool_failure_is_traced() -> None:
    dotnet = StubDotnet(search=[DotnetToolError(".NET unreachable")])
    response = await turn(make(ScriptedLlm(call("search_products", SEARCH_ARGS)), dotnet))
    assert [(t.name, t.status) for t in response.trace.tool_calls] == [("search_products", "error")]


async def test_lower_higher_preference_without_values_is_sent_with_the_empty_list_it_means() -> None:
    args = {
        **SEARCH_ARGS,
        "preferences": [{"field": "attribute.cushioning", "operator": "higher", "sourceText": "נוח"}],
    }
    dotnet = StubDotnet(search=[search_result()])
    await turn(make(ScriptedLlm(call("search_products", args), final()), dotnet))
    assert sent_to(dotnet)["search"]["preferences"][0]["values"] == []


async def test_a_shape_error_names_the_offending_path_for_the_repair() -> None:
    shape = DotnetToolError("400", 400, None, None, "One or more validation errors occurred.",
                            {"$.search.branches[0].must[0].values": ["The values field is required."]})  # fmt: skip
    dotnet = StubDotnet(search=[shape, search_result()])
    llm = ScriptedLlm(
        call("search_products", SEARCH_ARGS), call("search_products", SEARCH_ARGS, "tu_2"), final()
    )
    await turn(make(llm, dotnet))
    message = llm.received[1][0].response["error"]["message"]
    assert "$.search.branches[0].must[0].values: The values field is required." in message
