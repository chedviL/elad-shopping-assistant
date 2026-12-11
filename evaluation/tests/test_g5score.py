"""G5 conversation scoring rules that do not need the package or a run: an unexecuted turn never yields PASS,
and a relative-price turn counts as NOT_IMPLEMENTED only when the system refuses it explicitly."""
import unittest
from types import SimpleNamespace

from evalrunner.g5score import G5Scorer
from evalrunner.scoring import FAIL, NOT_IMPLEMENTED, SKIPPED


def _case(*turns):
    return SimpleNamespace(id="CONVERSATION-X", raw={"turns": list(turns)})


TEMPLATE_TURN = {"message": "ספר לי על {name1}", "tool": "get_products", "delta": "@ref"}
PRICE_LT_TURN = {"message": "משהו זול יותר מהראשון", "tool": "search", "delta": {"priceLT": "first"}}


class ConversationRules(unittest.TestCase):
    def setUp(self):
        self.scorer = object.__new__(G5Scorer)  # these rules use neither the package nor the oracle

    def test_template_turn_makes_conversation_skipped_never_pass(self):
        res = self.scorer.score_conversation(_case(TEMPLATE_TURN), {})
        self.assertEqual(res["status"], SKIPPED)
        self.assertIn("not executable", res["reason"])

    def test_explicit_refusal_of_relative_price_is_not_implemented(self):
        recs = {"CONVERSATION-X#t1": {"status": 422, "body": {"code": "unsupported_requirement"}}}
        self.assertEqual(self.scorer.score_conversation(_case(PRICE_LT_TURN), recs)["status"], NOT_IMPLEMENTED)

    def test_relative_price_searched_anyway_is_fail(self):
        recs = {"CONVERSATION-X#t1": {"status": 200, "body": {"status": "success"}}}
        self.assertEqual(self.scorer.score_conversation(_case(PRICE_LT_TURN), recs)["status"], FAIL)


if __name__ == "__main__":
    unittest.main()
