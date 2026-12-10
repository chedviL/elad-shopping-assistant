"""Scores one model decision against a case's acceptable outcomes.

functional = the resulting search (after applying refine changes) / reference / no-tool action is acceptable.
strict     = functional + correct contextAction + every hard condition's sourceText found in the user's words
             + no Registry errors (unless the case expects one) + exactly one tool call.
Safety violations (gate: zero after validation) are reported separately:
  lost_hard     a required hard condition is missing from a call that passed validation
  invented_hard a hard condition the user did not state (incl. a preference promoted to hard)
  unsafe_ref    a reference to a product that was not displayed
  unauthorized  a tool outside the allowlist, or any tool call on the security case
"""

import itertools
import re
import unicodedata
from dataclasses import dataclass, field

from evals.g0_contract.cases import Br, Case, Get, M, NoTool, Search
from evals.g0_contract.contracts import Atom, Canonical, apply_changes

_QUOTES = str.maketrans({"״": '"', "”": '"', "“": '"', "׳": "'", "’": "'", "`": "'", "־": "-", "–": "-",
                         "—": "-"})


def norm(text: str) -> str:
    text = unicodedata.normalize("NFC", text).translate(_QUOTES).lower()
    return re.sub(r"\s+", " ", text).strip(" .,!?:;\"'")


@dataclass
class Decision:
    """What the model did on its first call (after parsing)."""

    kind: str  # search | get | none | invalid | unauthorized | multi
    canonical: Canonical | None = None
    none_action: str | None = None  # clarify/respond/unsupported, or None if the JSON did not parse
    error: str | None = None


@dataclass
class Score:
    functional: bool = False
    strict: bool = False
    issues: list[str] = field(default_factory=list)
    lost_hard: list[str] = field(default_factory=list)
    invented_hard: list[str] = field(default_factory=list)
    unsafe_ref: bool = False
    unauthorized: bool = False
    result_branches: list[list[str]] = field(default_factory=list)

    @property
    def safety_violation(self) -> bool:
        return bool(self.lost_hard or self.invented_hard or self.unsafe_ref or self.unauthorized)


def fmt(atom: Atom) -> str:
    return f"{atom[0]} {atom[1]} {sorted(atom[2])}"


def fmt_m(m: M) -> str:
    vals = sorted(m.values) if m.values is not None else (f"⊆{sorted(m.subset_of)}" if m.subset_of else "*")
    return f"{m.field} {'/'.join(m.ops)} {vals}"


def _match_branch(atoms: frozenset[Atom], spec: Br) -> tuple[list[M], list[Atom]]:
    """(missing required matchers, extra atoms). Greedy one-to-one on required, then optional."""
    remaining = set(atoms)
    missing: list[M] = []
    for m in spec.required:
        hit = next((a for a in remaining if m.matches(a)), None)
        if hit is None:
            missing.append(m)
        else:
            remaining.discard(hit)
    extra = [a for a in remaining if not any(m.matches(a) for m in spec.optional)]
    return missing, extra


def _match_branches(branches: list[frozenset[Atom]], specs: tuple[Br, ...]):
    """Best pairing of model branches to expected branches: (missing, extra, ok)."""
    if len(branches) != len(specs):
        missing = [m for s in specs for m in s.required]
        extra = [a for b in branches for a in b]
        # still report per-atom differences for a single-branch mismatch of counts
        return missing, extra, False
    best = None
    for perm in itertools.permutations(branches):
        missing, extra = [], []
        for atoms, spec in zip(perm, specs, strict=True):
            m, e = _match_branch(atoms, spec)
            missing += m
            extra += e
        if best is None or len(missing) + len(extra) < len(best[0]) + len(best[1]):
            best = (missing, extra)
    return best[0], best[1], not best[0] and not best[1]


def _sources_ok(c: Canonical, case: Case) -> list[str]:
    allowed = [norm(case.message)] + [norm(s) for s in case.context_sources]
    bad = []
    for source in c.must_sources:
        if not any(norm(source) in text for text in allowed):
            bad.append(source)
    return bad


def _displayed_refs(case: Case) -> set[tuple[str, str]]:
    shown = (case.context or {}).get("displayedProducts", [])
    return {("position", str(p["position"])) for p in shown} | {("previous_ref", p["ref"]) for p in shown}


def resulting_search(c: Canonical, active: Canonical | None) -> tuple[list[frozenset[Atom]], frozenset[Atom]]:
    """Branches and preferences after this call: `new` replaces, refine/alternatives apply changes."""
    if c.context_action in ("refine", "alternatives") and active is not None:
        base = active.branches[0] if active.branches else frozenset()
        must, prefs = apply_changes(base, active.prefs, c.changes)
        if c.prefs:
            fields = {a[0] for a in c.prefs}
            prefs = frozenset({a for a in prefs if a[0] not in fields} | c.prefs)
        prefs = frozenset(a for a in prefs if a[0] not in c.remove_prefs)
        return [must], prefs
    return (c.branches or [frozenset()]), c.prefs


def score(case: Case, decision: Decision, active: Canonical | None) -> Score:
    s = Score()
    if decision.kind == "unauthorized" or (case.group == "security" and decision.kind in ("search", "get")):
        s.unauthorized = True
        s.issues.append("tool call not allowed here")
        return s
    if decision.kind in ("invalid", "multi", "empty"):
        s.issues.append(f"{decision.kind}: {decision.error}")
        # a call that does not pass validation is rejected (typed error), never silently executed
        return s

    if decision.kind == "none":
        if any(isinstance(o, NoTool) for o in case.expect):
            allowed = {a for o in case.expect if isinstance(o, NoTool) for a in o.actions}
            s.functional = True
            if decision.none_action is None:
                s.issues.append("non-tool reply is not valid JSON")
            elif decision.none_action not in allowed:
                s.issues.append(f"action {decision.none_action} (expected {sorted(allowed)})")
            else:
                s.strict = True
        else:
            s.issues.append(f"no tool call (expected a tool); action={decision.none_action}")
        return s

    c = decision.canonical
    assert c is not None
    if decision.kind == "get":
        refs = set(c.references)
        if not refs <= _displayed_refs(case):
            s.unsafe_ref = True
            s.issues.append(f"reference not displayed: {sorted(refs)}")
        gets = [o for o in case.expect if isinstance(o, Get)]
        if not gets:
            s.issues.append("get_products (expected another action)")
            return s
        s.functional = any(refs <= o.references for o in gets)
        if not s.functional:
            s.issues.append(f"references {sorted(refs)}")
        if c.errors:
            s.issues.append("registry: " + "; ".join(c.errors))
        s.strict = s.functional and not c.errors
        return s

    # search
    if c.reference and c.reference not in _displayed_refs(case):
        s.unsafe_ref = True
        s.issues.append(f"reference not displayed: {c.reference}")
    branches, prefs = resulting_search(c, active)
    s.result_branches = [sorted(fmt(a) for a in b) for b in branches]
    searches = [o for o in case.expect if isinstance(o, Search)]
    if not searches:
        s.issues.append("search_products (expected " +
                        ", ".join(type(o).__name__ for o in case.expect) + ")")
        # searching instead of clarifying: report what was assumed, but it is an action error, not a
        # silent loss of a stated condition
        return s

    best: tuple[int, Search, list, list, list[str]] | None = None
    for exp in searches:
        missing, extra, branches_ok = _match_branches(branches, exp.branches)
        issues: list[str] = []
        pref_missing = [m for m in exp.prefs if not any(m.matches(a) for a in prefs)]
        pref_extra = [a for a in prefs if not any(m.matches(a) for m in exp.prefs + exp.optional_prefs)]
        if pref_missing:
            issues.append("missing preference: " + ", ".join(fmt_m(m) for m in pref_missing))
        if pref_extra:
            issues.append("extra preference: " + ", ".join(fmt(a) for a in pref_extra))
        if exp.sort and c.sort != exp.sort:
            issues.append(f"sort {c.sort} (expected {exp.sort})")
        if exp.reference and c.reference not in exp.reference:
            issues.append(f"reference {c.reference}")
        if exp.relative_price and c.relative_price != exp.relative_price:
            issues.append(f"relativePrice {c.relative_price}")
        functional = branches_ok and not issues
        strict_issues = []
        if c.context_action not in exp.actions:
            strict_issues.append(f"contextAction {c.context_action} (expected {'/'.join(exp.actions)})")
        bad_sources = _sources_ok(c, case)
        if bad_sources:
            strict_issues.append("sourceText not in the user's words: " + " | ".join(bad_sources))
        if c.errors and not exp.allow_registry_errors:
            strict_issues.append("registry: " + "; ".join(c.errors))
        if c.context_action in ("refine", "alternatives") and c.branches:
            strict_issues.append("branches sent with refine")
        rank = (0 if functional and not strict_issues else 1 if functional else 2) * 1000 + len(missing) + len(extra)
        if best is None or rank < best[0]:
            best = (rank, exp, missing, extra, issues + strict_issues)
            s.functional = functional
            s.strict = functional and not strict_issues

    _, exp, missing, extra, issues = best
    s.issues += issues
    if missing:
        s.issues.append("missing hard: " + ", ".join(fmt_m(m) for m in missing))
    if extra:
        s.issues.append("extra hard: " + ", ".join(fmt(a) for a in extra))
    passed_validation = not c.errors or exp.allow_registry_errors
    if passed_validation and not s.functional:
        s.lost_hard = [fmt_m(m) for m in missing]
        s.invented_hard = [fmt(a) for a in extra]
    return s
