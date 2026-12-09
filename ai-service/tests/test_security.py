from tests.conftest import AUTH, client_for


def test_health_is_public_and_reveals_nothing(client):
    response = client.get("/health")
    assert response.status_code == 200
    assert response.json() == {"status": "ok"}


def test_internal_route_requires_token(client):
    assert client.get("/internal/status").status_code == 401


def test_internal_route_rejects_wrong_token(client):
    assert client.get("/internal/status", headers={"Authorization": "Bearer nope"}).status_code == 401


def test_internal_route_accepts_correct_token(client):
    response = client.get("/internal/status", headers=AUTH)
    assert response.status_code == 200
    body = response.json()
    assert body["llmProvider"] == "fake"
    assert body["embeddingDimensions"] == 768


def test_fails_closed_when_no_token_is_configured():
    with client_for(ai_service_token="") as c:
        assert c.get("/internal/status", headers={"Authorization": "Bearer "}).status_code == 401
        assert c.get("/internal/status", headers=AUTH).status_code == 401
