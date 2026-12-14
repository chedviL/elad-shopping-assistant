"""G8 F7: the critic gets the store's color families (search decision S5) for the colors in the data."""

import json

from app.chat.audit import AUDIT_SYSTEM, audit_message
from app.chat.catalog import color_families

SNAPSHOT_COLORS = {
    "colors": [
        {"code": "red", "nameHe": "אדום", "family": "red"},
        {"code": "burgundy", "nameHe": "בורדו", "family": "red"},
        {"code": "blue", "nameHe": "כחול", "family": "blue"},
        {"code": "turquoise", "nameHe": "טורקיז", "family": "blue"},
        {"code": "navy", "nameHe": "כחול נייבי", "family": "blue"},
    ]
}
_VARIANTS = [{"ref": "c1.v1", "color": "טורקיז"}, {"ref": "c1.v2", "color": "בורדו"}]
VIEW = {"status": "success", "products": [{"ref": "c1", "variants": _VARIANTS}]}


def test_the_family_table_comes_from_the_snapshot_in_hebrew() -> None:
    families = color_families(SNAPSHOT_COLORS)
    assert families["בורדו"] == "אדום" and families["טורקיז"] == "כחול" and families["כחול נייבי"] == "כחול"


def test_the_critic_gets_the_families_of_the_colors_in_the_data_only() -> None:
    payload = json.loads(
        audit_message(
            customer_message="יש בכחול?",
            earlier_customer_messages=[],
            conversation=None,
            tool_views=[VIEW],
            segments=[{"id": "s1", "text": "יש אותו בטורקיז, מגווני הכחול."}],
            recommendations=[],
            deterministic_findings=[],
            color_families=color_families(SNAPSHOT_COLORS),
        )  # fmt: skip
    )
    assert payload["colorFamilies"] == {"טורקיז": "כחול", "בורדו": "אדום"}  # navy is not in the data


def test_the_family_rule_keeps_an_exact_named_shade_exact() -> None:
    # A general color is met by its family; a shade the customer named is met only by that shade.
    assert "met by every shade of that family" in AUDIT_SYSTEM
    assert "A specific shade the customer named is met only by that exact shade" in AUDIT_SYSTEM


def test_without_a_family_table_the_payload_is_unchanged_in_meaning() -> None:
    payload = json.loads(
        audit_message(
            customer_message="x",
            earlier_customer_messages=[],
            conversation=None,
            tool_views=[VIEW],
            segments=[],
            recommendations=[],
            deterministic_findings=[],
        )  # fmt: skip
    )
    assert payload["colorFamilies"] == {}
