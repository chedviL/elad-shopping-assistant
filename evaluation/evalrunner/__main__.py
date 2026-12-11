"""Command line entry:  uv run --project evaluation python -m evalrunner <command> ...   (from evaluation/)

  verify                              package integrity, data-version identity, oracle re-run and cross-check (no system)
  list    [selection]                 selected cases with what the deterministic runner can do for them
  run     --suite S [selection]       prepare -> execute against the system -> score -> reports/<run-id>/
  score   --run RUN_ID                re-score an executed run (e.g. after updating triage.json)
  compare RUN_A RUN_B                 status changes between two runs (regression view)

Suites: smoke | deterministic (= g1g2: every G1/G2 case, no LLM) | regression (suites/regression.txt) | full (all 613;
non-deterministic layers get SKIPPED / NOT_IMPLEMENTED) | llm | e2e | performance (not runnable yet: they report why).
Selection: --id ID (repeatable) --stage G2 --layer attribute --priority P0.
"""
from __future__ import annotations

import argparse
import json
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path

from . import integrity, plan, report
from .package import CATALOG_RELEASE, EVAL_ROOT, REPO_ROOT, Package, catalog_data_dir
from .g5score import G5Scorer
from . import g5plan
from .scoring import Scorer, load_records

RUNS = EVAL_ROOT / "runs"
REPORTS = EVAL_ROOT / "reports"
PRODUCTION_DIRS = ["backend/Shopping.Api", "backend/Shopping.Application", "backend/Shopping.Infrastructure",
                   "backend/Shopping.Domain", "ai-service/app"]
SUITES = {
    "smoke": {"layers": ["smoke"]},
    "deterministic": {"stages": ["G1", "G2"]},
    "g1g2": {"stages": ["G1", "G2"]},
    "regression": {},
    "full": {},
    "llm": {"stages": ["G0", "G4", "G5"]},
    "e2e": {"stages": ["G6"], "layers": ["ui-acceptance"]},
    "performance": {"layers": ["performance"]},
    "embeddings": {},
    # G5 baseline: all non-paid layers in ONE executor run (structured G1/G2 + refine chains + finalize under data change
    # + semantic eligible pools + tool-boundary probes). Everything else stays SKIPPED with its reason (live-run plan).
    "g5": {"stages": ["G0", "G1", "G2", "G3", "G4", "G5"]},
}
EMB_PLAN = EVAL_ROOT / "experiments" / "EMB-01-embedding-comparison.md"
EMB_QUERIES = EVAL_ROOT / "experiments" / "emb-01-queries.draft.json"
EMB_CONFIGS = ["A gemini-embedding-2/768/task-prefix-v1 (production)", "B1 gemini/1536", "B2 gemini/3072", "B3 gemini/768 no prefix",
               "B4 gemini/768 alt instruction", "C1 text-embedding-3-large/native", "C2 text-embedding-3-large/768",
               "D1 voyage-4-large/default", "D2 voyage-4-large/768"]
NOT_RUNNABLE = {
    "llm": "Real-LLM cases (G0 intent/tool, G4 resilience, G5 grounding/conversation) need adapters to the chat flow that "
           "does not exist yet. When it does: --provider gemini|anthropic --allow-paid --max-calls N, with a call estimate first.",
    "e2e": "End-to-end/UI cases need a running deployed stack and a browser driver (G6).",
    "performance": "Load cases need an explicit, budgeted load run (G6); not part of the deterministic suite.",
}
KNOWN_LIMITATIONS = [
    "Suite 'deterministic' executes G1/G2 only. Suite 'g5' adds, without any LLM or embedding call: conversation refine "
    "mechanics (ideal tool calls translated from the package's expected state), finalize under data change (catalog "
    "mutation + restore + control), the hard-filter pool of semantic cases, and contract/security probes. G0 intent, "
    "semantic ranking, LLM tool choice and natural-answer quality need a live (paid) run and are reported as SKIPPED; "
    "G6 is NOT_IMPLEMENTED.",
    "The system is driven at the tool contract (POST /internal/tools/*) with the package query fed directly; "
    "natural-language messages (end-to-end) are not used in this run.",
    "Conversation turns written as unresolved package templates are SKIPPED, and a conversation with any skipped turn is "
    "SKIPPED as a whole (never PASS).",
    "Latency is measured in-process (TestServer + PostgreSQL in a container) on a developer machine: not production latency.",
    "Complete sets beyond the tool limits (24 products, 6 SKUs per product) are reconstructed with catalog-derived partition "
    "requests; partitions are verified to add up to the system's own pre-limit counts.",
    "The package truth sets were computed by the external oracle and re-derived by an independent cross-check; the semantic "
    "relevance labels (G3) are first-pass judgments, not double-blind reviewed.",
    "Ambiguous natural-language intents (e.g. 'white sneakers' vs 'white women's sneakers') are a G0/G4 concern and are not "
    "decided by this run; G2 cases state their constraints explicitly.",
]


def git(*args: str) -> str:
    return subprocess.run(["git", *args], cwd=REPO_ROOT, capture_output=True, text=True, encoding="utf-8").stdout.strip()


def system_info() -> dict:
    commit = git("rev-parse", "HEAD")
    changed = git("status", "--porcelain", "--", *PRODUCTION_DIRS).splitlines()
    base = git("merge-base", "HEAD", "phase-4-search-g0") or commit
    diff = git("diff", "--name-only", base, "--", *PRODUCTION_DIRS).splitlines()
    return {"gitCommit": commit, "branch": git("rev-parse", "--abbrev-ref", "HEAD"), "productionCodeBase": base,
            "productionCodeChanges": [c.strip() for c in changed] + diff}


def select(pkg: Package, args) -> tuple[list, dict]:
    suite = SUITES[args.suite] if getattr(args, "suite", None) else {}
    ids = list(args.id or [])
    if getattr(args, "suite", None) == "regression":
        path = EVAL_ROOT / "suites" / "regression.txt"
        ids += [l.split("#")[0].strip() for l in path.read_text(encoding="utf-8").splitlines() if l.split("#")[0].strip()]
    stages = args.stage or suite.get("stages")
    layers = args.layer or suite.get("layers")
    if getattr(args, "suite", None) == "e2e":  # either G6 or UI layer
        cases = [c for c in pkg.cases if c.stage == "G6" and c.layer != "performance"]
    else:
        cases = pkg.select(ids=ids or None, stages=stages, layers=layers, priorities=args.priority)
    return cases, {"ids": ids or None, "stages": stages, "layers": layers, "priorities": args.priority}


def cmd_verify(_args) -> int:
    checks = integrity.run_all(Package())
    for c in checks:
        print(f"{c['status']:7} {c['name']}\n        {c['detail']}")
    return 0 if all(c["status"] == "PASS" for c in checks) else 1


def cmd_list(args) -> int:
    pkg = Package()
    cases, _ = select(pkg, args)
    for c in cases:
        print(f"{c.id:16} {c.stage} {c.layer:20} {c.priority} {plan.executable_kind(c) or '-':7} {c.title}")
    print(f"{len(cases)} cases")
    return 0


def build_report(pkg: Package, run_id: str, args, cases, selection, records, executed, started, execution) -> dict:
    failed = execution.get("exitCode") not in (None, 0)
    results = Scorer(pkg).score(cases, records, executed, execution_failed=failed)
    probes = None
    if args.suite == "g5":
        if executed:
            layered = {r["id"]: r for r in G5Scorer(pkg).score(cases, records)}
            results = [layered.get(r["id"], r) for r in results]
            probes = G5Scorer.probe_summary(records)
        elif failed:
            layered_ids = {c.id for c in cases if c.layer == "conversation" or (c.layer == "grounding" and "mutation" in c.raw)
                           or (c.layer == "semantic-hybrid" and c.query is not None)}
            results = [r | {"status": "ERROR", "classification": "INFRASTRUCTURE_ERROR",
                            "reason": "system execution produced no responses"} if r["id"] in layered_ids else r for r in results]
    summary = report.summarize(results)
    root = catalog_data_dir()
    products_sha = integrity.sha256_file(root / "releases" / "r2.2" / "catalog-products-r2.2.json") if root else "unknown"
    provider = getattr(args, "provider", None)
    return {
        "schema": report.REPORT_SCHEMA, "runId": run_id, "suite": args.suite, "depth": args.depth, "selection": selection,
        "startedAt": started, "finishedAt": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "system": system_info(),
        "package": {"version": pkg.version, "sourceSha256": pkg.manifest["source"]["sha256"], "cases": len(pkg.cases)},
        "catalog": {"release": CATALOG_RELEASE, "productsSha256": products_sha,
                    "packageCatalogSha256": integrity.sha256_file(pkg.root / "catalog.json")},
        "provider": {"llm": provider or "none", "model": None,
                     "note": "deterministic run: no LLM and no embedding calls" if not provider else "provider requested"},
        "integrity": integrity.run_all(pkg),
        "execution": execution,
        "summary": summary, "releaseDecision": report.release_decision(summary),
        "metrics": report.metrics(results), "latency": report.latency(results, records),
        "usage": {"toolHttpCalls": sum(1 + len(r.get("partitions", [])) for r in records.values()),
                  "llmCalls": 0, "tokens": 0, "cost": "0 (no paid calls)"},
        "knownLimitations": KNOWN_LIMITATIONS,
        "cases": results,
        "probes": probes,
    }


def embeddings_plan(args) -> int:
    """EMB-01 is documented, not implemented: print the plan and the call volume; never call a provider."""
    queries = [q for q in json.loads(EMB_QUERIES.read_text(encoding="utf-8"))["queries"] if q["slice"] != "excluded"]
    docs, n = 300, len(queries)
    print(f"EMB-01 embedding comparison is planned, not runnable yet. Plan: {EMB_PLAN}")
    print(f"Configurations ({len(EMB_CONFIGS)}): " + "; ".join(EMB_CONFIGS))
    print(f"Per configuration: {docs} document embeddings + {n} queries x {args.reps} reps = {n * args.reps} query calls (+5 warm-up).")
    print(f"Total: {docs * len(EMB_CONFIGS)} document embeddings, {(n * args.reps + 5) * len(EMB_CONFIGS)} query calls. "
          "Cost = provider-reported tokens x documented rate on the run date. No call was made; the active index is untouched.")
    return 0


def cmd_run(args) -> int:
    if args.suite == "embeddings":
        return embeddings_plan(args)
    if args.suite in NOT_RUNNABLE and not args.id:
        print(f"Suite '{args.suite}' is not runnable yet: {NOT_RUNNABLE[args.suite]}")
        if args.suite == "llm":
            n = len(select(Package(), args)[0])
            print(f"Estimate when available: {n} cases x {args.reps} repetitions x up to 4 model calls = "
                  f"up to {n * args.reps * 4} model calls. No call was made.")
        print("Writing a report with the reason for every case (nothing executed).")
    pkg = Package()
    cases, selection = select(pkg, args)
    if not cases:
        print("No cases selected."); return 2
    started = datetime.now(timezone.utc)
    run_id = started.strftime("%Y%m%d-%H%M%S") + f"-{args.suite}"
    io = RUNS / run_id / "io"
    extra = g5plan.build(pkg, cases) if args.suite == "g5" else None
    calls = plan.build(pkg, cases, io, args.depth, extra) if args.suite not in NOT_RUNNABLE else []
    print(f"run {run_id}: {len(cases)} selected, {len(calls)} executable against the system")
    executed = False
    execution = {"executed": False}
    meta_path = RUNS / run_id / "meta.json"

    def save_meta():  # written before execution too, so an interrupted run can still be scored with `score --run`
        meta_path.write_text(json.dumps({"args": vars(args), "selection": selection, "execution": execution,
                                         "startedAt": started.isoformat(timespec="seconds")}, default=str, indent=1), encoding="utf-8")
    save_meta()
    if calls and not args.no_system:
        cmd = ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(EVAL_ROOT / "run-system.ps1"),
               "-RunDir", str(io), "-MinAvailableMB", str(args.min_available_mb)]
        if args.skip_build:
            cmd.append("-SkipBuild")
        code = subprocess.run(cmd).returncode
        exec_file = io / "execution.json"
        execution = json.loads(exec_file.read_text(encoding="utf-8")) if exec_file.exists() else {}
        execution.update(executed=code == 0, exitCode=code)
        executed = (io / "responses.jsonl").exists()
        if code == 3 and not executed:
            # Pre-flight refusal (development containers running or not enough free memory): nothing ran, so no report
            # is written; meta.json records the attempt.
            save_meta()
            print("system execution refused by the pre-flight check; no report written. Try again later.")
            return 3
        if code != 0:
            print(f"system execution exited with {code}; missing responses are reported as ERROR / INFRASTRUCTURE_ERROR")
    records = load_records(io)
    save_meta()
    rep = build_report(pkg, run_id, args, cases, selection, records, executed, started.isoformat(timespec="seconds"), execution)
    report.write(rep, REPORTS / run_id)
    s = rep["summary"]
    print(json.dumps(s["byStatus"]), "classification:", json.dumps(s["failuresByClassification"]), "->", rep["releaseDecision"]["verdict"])
    print(f"report: {REPORTS / run_id / 'report.md'}")
    return 0 if rep["releaseDecision"]["verdict"] != "BLOCKED" else 1


def cmd_score(args) -> int:
    meta = json.loads((RUNS / args.run / "meta.json").read_text(encoding="utf-8"))
    ns = argparse.Namespace(**meta["args"])
    out_id = args.run
    if args.suite and args.suite != ns.suite:  # same execution, wider/narrower view (e.g. full: all 613 with reasons)
        ns.suite, ns.stage, ns.layer, ns.id = args.suite, None, None, None
        out_id = f"{args.run}-as-{args.suite}"
    pkg = Package()
    cases, selection = select(pkg, ns)
    io = RUNS / args.run / "io"
    records = load_records(io)
    execution = dict(meta["execution"])
    if (io / "execution.json").exists():
        execution.update(json.loads((io / "execution.json").read_text(encoding="utf-8")), executed=True)
    execution["scoredSeparately"] = True
    rep = build_report(pkg, out_id, ns, cases, selection, records, bool(records), meta["startedAt"], execution)
    report.write(rep, REPORTS / out_id)
    print(json.dumps(rep["summary"]["byStatus"]), json.dumps(rep["summary"]["failuresByClassification"]), rep["releaseDecision"]["verdict"])
    return 0


def cmd_compare(args) -> int:
    a, b = (json.loads((REPORTS / r / "results.json").read_text(encoding="utf-8")) for r in (args.run_a, args.run_b))
    sa, sb = ({c["id"]: c["status"] for c in x["cases"]} for x in (a, b))
    changed = [(i, sa.get(i), sb.get(i)) for i in sorted(set(sa) | set(sb)) if sa.get(i) != sb.get(i)]
    print(f"{a['runId']} ({a['system']['gitCommit'][:10]}) -> {b['runId']} ({b['system']['gitCommit'][:10]}): {len(changed)} changes")
    for i, x, y in changed:
        flag = "REGRESSION" if x == "PASS" and y != "PASS" else ""
        print(f"  {i:16} {x} -> {y} {flag}")
    return 1 if any(x == "PASS" and y != "PASS" for _, x, y in changed) else 0


def main(argv=None) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    p = argparse.ArgumentParser(prog="evalrunner", description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = p.add_subparsers(dest="command", required=True)
    sub.add_parser("verify").set_defaults(func=cmd_verify)
    for name, func in (("list", cmd_list), ("run", cmd_run)):
        sp = sub.add_parser(name)
        sp.add_argument("--suite", choices=sorted(SUITES), default="deterministic" if name == "run" else None)
        sp.add_argument("--id", action="append")
        sp.add_argument("--stage", action="append")
        sp.add_argument("--layer", action="append")
        sp.add_argument("--priority", action="append")
        sp.add_argument("--depth", choices=["full", "counts"], default="full",
                        help="full: reconstruct complete sets with partition requests; counts: one request per case")
        sp.add_argument("--provider", choices=["gemini", "anthropic", "fake"], help="LLM suites only (same truth for every provider)")
        sp.add_argument("--allow-paid", action="store_true", help="required for any paid model call (none exist yet)")
        sp.add_argument("--reps", type=int, default=3)
        sp.add_argument("--no-system", action="store_true", help="prepare and report only; do not execute")
        sp.add_argument("--skip-build", action="store_true")
        sp.add_argument("--min-available-mb", type=int, default=650)
        sp.set_defaults(func=func)
    sp = sub.add_parser("score"); sp.add_argument("--run", required=True); sp.add_argument("--suite", choices=sorted(SUITES))
    sp.set_defaults(func=cmd_score)
    sp = sub.add_parser("compare"); sp.add_argument("run_a"); sp.add_argument("run_b"); sp.set_defaults(func=cmd_compare)
    args = p.parse_args(argv)
    if args.command == "run" and args.provider == "fake":
        print("NOTE: the fake provider is a deterministic stub. Its results are never evidence of real-model quality.")
    return args.func(args)


if __name__ == "__main__":
    sys.exit(main())
