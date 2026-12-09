"""Orchestration behaviour with fake/scripted models and a mocked .NET (no network)."""

import json
import logging

import httpx

from app.providers.base import LlmTurn, ProviderError, ToolCall, ToolSpec
from tests.conftest import AUTH, TOOLS_TOKEN, client_for

FOUND = {
    "status": "found",
    "item": {
        "id": 1,
        "sku": "SKL-001",
        "nameHe": "תיק גב שחור לעבודה",
        "price": 249.9,
        "currency": "ILS",
        "stockQuantity": 7,
        "inStock": True,
    },
}
NEAREST = {
    "model": "fake-hash-768",
    "dimensions": 768,
    "items": [{"id": 1, "sku": "SKL-001", "nameHe": "תיק", "distance": 0.12}],
}


class ScriptedLlm:
    """Returns pre-defined turns, to drive the orchestrator into specific paths."""

    name = "scripted"
    model = "scripted-model"

    def __init__(self, turns: list[LlmTurn] | None = None, fail: bool = False, always_tool: bool = False):
        self.turns = list(turns or [])
        self.fail = fail
        self.always_tool = always_tool
        self.calls = 0

    def start(self, *, system: str, user_message: str, tools: list[ToolSpec]):
        return self

    async def next(self, tool_results=None) -> LlmTurn:
        self.calls += 1
        if self.fail:
            raise ProviderError("quota exceeded (429)")
        if self.always_tool:
            return LlmTurn(text=None, tool_calls=[ToolCall(name="lookup_test_sku", args={"sku": "SKL-001"})])
        return self.turns.pop(0)


def test_full_skeleton_run_calls_dotnet_tool_with_service_token_and_correlation_id(dotnet):
    lookup = dotnet.post("/internal/tools/skeleton/lookup-sku").respond(200, json=FOUND)
    nearest = dotnet.post("/internal/tools/skeleton/nearest").respond(200, json=NEAREST)

    with client_for() as c:
        response = c.post(
            "/internal/skeleton/run",
            json={"message": "מה המחיר של SKL-001?"},
            headers={**AUTH, "X-Correlation-Id": "corr-123"},
        )

    assert response.status_code == 200
    body = response.json()
    assert body["correlationId"] == "corr-123"
    assert body["llmCalls"] == 2
    assert body["toolCalls"][0]["status"] == "ok"
    assert "249.9" in body["answer"] and "במלאי" in body["answer"]
    assert body["nearest"]["status"] == "ok" and body["nearest"]["items"][0]["sku"] == "SKL-001"

    tool_request = lookup.calls.last.request
    assert tool_request.headers["Authorization"] == f"Bearer {TOOLS_TOKEN}"
    assert tool_request.headers["X-Correlation-Id"] == "corr-123"
    assert json.loads(tool_request.content) == {"sku": "SKL-001"}

    nearest_body = json.loads(nearest.calls.last.request.content)
    assert len(nearest_body["embedding"]) == 768 and nearest_body["model"] == "fake-hash-768"


def test_unknown_tool_is_rejected_and_never_reaches_dotnet(dotnet):
    lookup = dotnet.post("/internal/tools/skeleton/lookup-sku").respond(200, json=FOUND)
    dotnet.post("/internal/tools/skeleton/nearest").respond(200, json=NEAREST)
    llm = ScriptedLlm(
        [
            LlmTurn(text=None, tool_calls=[ToolCall(name="drop_database", args={})]),
            LlmTurn(text="done"),
        ]
    )

    with client_for(llm=llm) as c:
        body = c.post("/internal/skeleton/run", json={"message": "x"}, headers=AUTH).json()

    assert body["toolCalls"][0] == {
        "name": "drop_database",
        "arguments": {},
        "status": "rejected",
        "result": None,
        "error": "unknown_tool",
    }
    assert not lookup.called


def test_invalid_tool_arguments_are_rejected(dotnet):
    lookup = dotnet.post("/internal/tools/skeleton/lookup-sku").respond(200, json=FOUND)
    dotnet.post("/internal/tools/skeleton/nearest").respond(200, json=NEAREST)
    llm = ScriptedLlm(
        [
            LlmTurn(
                text=None,
                tool_calls=[ToolCall(name="lookup_test_sku", args={"sku": "SKL-001", "sql": "DROP"})],
            ),
            LlmTurn(text="done"),
        ]
    )

    with client_for(llm=llm) as c:
        body = c.post("/internal/skeleton/run", json={"message": "x"}, headers=AUTH).json()

    assert body["toolCalls"][0]["error"] == "invalid_arguments"
    assert not lookup.called


def test_tool_loop_is_bounded_by_the_budget(dotnet):
    dotnet.post("/internal/tools/skeleton/lookup-sku").respond(200, json=FOUND)
    dotnet.post("/internal/tools/skeleton/nearest").respond(200, json=NEAREST)
    llm = ScriptedLlm(always_tool=True)

    with client_for(llm=llm, max_tool_rounds=2) as c:
        body = c.post("/internal/skeleton/run", json={"message": "x"}, headers=AUTH).json()

    assert llm.calls == 3  # first call + one per allowed round
    assert any(s["name"] == "budget" and s["status"] == "error" for s in body["steps"])


def test_tool_failure_is_not_presented_as_not_found(dotnet):
    dotnet.post("/internal/tools/skeleton/lookup-sku").respond(
        503, json={"code": "db_down"}, headers={"content-type": "application/problem+json"}
    )
    dotnet.post("/internal/tools/skeleton/nearest").respond(200, json=NEAREST)

    with client_for() as c:
        body = c.post("/internal/skeleton/run", json={"message": "SKL-001?"}, headers=AUTH).json()

    assert body["toolCalls"][0]["status"] == "error"
    assert "תקלה" in body["answer"] and "לא נמצא" not in body["answer"]


def test_llm_failure_is_an_error_response_not_an_empty_answer(dotnet):
    with client_for(llm=ScriptedLlm(fail=True)) as c:
        response = c.post("/internal/skeleton/run", json={"message": "x"}, headers=AUTH)

    assert response.status_code == 502
    assert response.json()["code"] == "llm_unavailable"


def test_vector_step_failure_is_reported_but_not_fatal(dotnet):
    dotnet.post("/internal/tools/skeleton/lookup-sku").respond(200, json=FOUND)
    dotnet.post("/internal/tools/skeleton/nearest").mock(side_effect=httpx.ConnectError("down"))

    with client_for() as c:
        response = c.post("/internal/skeleton/run", json={"message": "SKL-001"}, headers=AUTH)

    assert response.status_code == 200
    assert response.json()["nearest"]["status"] == "error"


def test_message_length_is_validated():
    with client_for() as c:
        assert c.post("/internal/skeleton/run", json={"message": ""}, headers=AUTH).status_code == 422
        assert c.post("/internal/skeleton/run", json={"message": "x" * 2001}, headers=AUTH).status_code == 422


def test_indexing_embeds_each_document_and_stores_it_through_dotnet(dotnet):
    dotnet.get("/internal/index/skeleton/documents").respond(
        200, json={"dimensions": 768, "documents": [{"id": 1, "text": "תיק"}, {"id": 2, "text": "נעליים"}]}
    )
    save1 = dotnet.put("/internal/index/skeleton/documents/1/embedding").respond(204)
    save2 = dotnet.put("/internal/index/skeleton/documents/2/embedding").respond(204)

    with client_for() as c:
        body = c.post("/internal/skeleton/index", headers=AUTH).json()

    assert body == {"embeddingModel": "fake-hash-768", "requested": 2, "indexed": 2}
    assert save1.called and save2.called
    assert len(json.loads(save1.calls.last.request.content)["embedding"]) == 768


def test_indexing_refuses_dimension_mismatch(dotnet):
    dotnet.get("/internal/index/skeleton/documents").respond(200, json={"dimensions": 1536, "documents": []})

    with client_for() as c:
        response = c.post("/internal/skeleton/index", headers=AUTH)

    assert response.status_code == 502
    assert response.json()["code"] == "embedding_unavailable"


def test_run_is_logged_with_correlation_id_but_without_message_or_answer(dotnet, caplog):
    dotnet.post("/internal/tools/skeleton/lookup-sku").respond(200, json=FOUND)
    dotnet.post("/internal/tools/skeleton/nearest").respond(200, json=NEAREST)
    secret_text = "SKL-001 הודעה-פרטית-שלא-תירשם"

    with caplog.at_level(logging.INFO, logger="app.api.routes"), client_for() as c:
        response = c.post(
            "/internal/skeleton/run",
            json={"message": secret_text},
            headers={**AUTH, "X-Correlation-Id": "corr-log-1"},
        )

    assert response.status_code == 200
    summary = [r.getMessage() for r in caplog.records if r.getMessage().startswith("skeleton.run")]
    assert len(summary) == 1
    assert "correlation=corr-log-1" in summary[0]
    assert "tools=lookup_test_sku:ok" in summary[0]
    assert "הודעה-פרטית" not in caplog.text  # the user's message is never logged
    assert response.json()["answer"] not in caplog.text  # nor the model's answer
