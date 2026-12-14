"""G8 F6: two false alarms of the deterministic checks are gone; the real problems are still caught."""

from app.chat.facts import FactBook, ProductEntry, ValueEntry, number_key
from app.chat.grounding import _numbers


def _book() -> FactBook:
    book = FactBook()
    book.products["c1"] = ProductEntry(
        ref="c1", product_id="1", name="תיק מחשב", match_class="structured_pass", source="search",
        variants={"c1.v1": "11"}, attributes=frozenset({"weight_g", "target_audience"}), has_description=True,
        search_arguments=None,
    )  # fmt: skip
    book.products["c2"] = ProductEntry(
        ref="c2", product_id="2", name="צעיף", match_class="structured_pass", source="search",
        variants={"c2.v1": "21"}, attributes=frozenset({"material"}), has_description=False,
        search_arguments=None,
    )  # fmt: skip
    book.values["c1.v1.price"] = ValueEntry("c1.v1.price", "c1", "1", "11", "effective_price", "490.00")
    book.data_numbers |= {number_key("490")}  # weight_g "490 g" was in the product data the model saw
    return book


def _codes(text: str, book: FactBook, customer: set[str] | None = None) -> list[str]:
    prices = {number_key(v.seen) for v in book.values.values()}
    return [f.code for f in _numbers("s1", text, customer or set(), prices, set(), {"3"}, book)]


def test_a_weight_in_grams_is_not_a_price_even_after_the_word_for_weight() -> None:
    book = _book()
    assert _codes("התיק הקל ביותר, במשקל 490 גרם, עם תא מחשב.", book) == []
    assert _codes("הוא שוקל 490 גרם בלבד.", book) == []


def test_a_typed_price_is_still_caught_including_the_same_number_as_the_weight() -> None:
    book = _book()
    assert _codes("התיק עולה 490 ₪.", book) == ["raw_price"]
    assert _codes("התיק במחיר 490 שקל.", book) == ["raw_price"]
    book.values["c1.v2.price"] = ValueEntry("c1.v2.price", "c1", "1", "12", "effective_price", "359.90")
    assert _codes("מחירו 359.90, משתלם.", book) == ["raw_price"]


def test_a_measure_the_model_never_saw_stays_a_signal_for_the_audit() -> None:
    assert _codes("הוא שוקל 350 גרם.", _book()) == ["raw_number"]


def test_audience_resolves_only_to_a_target_audience_the_product_really_has() -> None:
    book = _book()
    assert book.owner("c1.audience") == "c1" and book.is_known("c1.audience")
    assert book.owner("c2.audience") is None  # no target_audience on this product: still unknown
    assert book.owner("c1.made_up_field") is None
