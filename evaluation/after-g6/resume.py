"""Resume support for a live phase interrupted by the memory guard (the tool host is killed, the runner stops cleanly).

    python after-g6/resume.py <run dir> <phase> <scenarios-file-or-regression>   # prints the ids still to run ('' = done)

A scenario counts as done only when every repeat and every turn was recorded without a technical error. Complete leading repeats
of an interrupted scenario are kept (the rerun starts at the first incomplete repeat: --ids ID@r); the other records are moved, not
deleted, to records-<phase>-technical-errors.jsonl (cut turns) or records-<phase>-superseded.jsonl (completed turns of a
scenario that is rerun); the scenario is then rerun from the start.
"""

from __future__ import annotations

import json
import sys
from pathlib import Path


def main() -> None:
    run, phase, source = Path(sys.argv[1]), sys.argv[2], sys.argv[3]
    doc = json.loads(Path(source).read_text(encoding="utf-8"))
    if phase == "regression":
        wanted = [s for s in doc["scenarios"]]
    else:
        group = "main" if phase in ("smoke", "main") else "supplement"
        wanted = [s for s in doc["scenarios"] if s["group"] == group]
    path = run / f"records-{phase}.jsonl"
    recs = [json.loads(line) for line in path.read_text(encoding="utf-8").splitlines() if line] if path.exists() else []
    keep, tech, superseded, todo = [], [], [], []
    for s in wanted:
        mine = [r for r in recs if r["scenario"] == s["id"]]
        expected = {(rep, t) for rep in range(1, s["repeats"] + 1) for t in range(1, len(s["turns"]) + 1)}
        ok = {(r["rep"], r["turn"]) for r in mine if not r.get("error")}
        if expected <= ok and len(mine) == len(expected):
            keep += mine
            continue
        # keep the leading repeats that are complete and clean; rerun from the first incomplete one
        turns = len(s["turns"])
        done_reps = 0
        for rep in range(1, s["repeats"] + 1):
            rr = [r for r in mine if r["rep"] == rep]
            if len(rr) == turns and not any(r.get("error") for r in rr):
                done_reps = rep
            else:
                break
        keep += [r for r in mine if r["rep"] <= done_reps]
        rest = [r for r in mine if r["rep"] > done_reps]
        todo.append(s["id"] + (f"@{done_reps + 1}" if done_reps else ""))
        tech += [r for r in rest if r.get("error")]
        superseded += [r for r in rest if not r.get("error")]
    if tech or superseded:
        with (run / f"records-{phase}-technical-errors.jsonl").open("a", encoding="utf-8") as f:
            f.writelines(json.dumps(r, ensure_ascii=False) + "\n" for r in tech)
        with (run / f"records-{phase}-superseded.jsonl").open("a", encoding="utf-8") as f:
            f.writelines(json.dumps(r, ensure_ascii=False) + "\n" for r in superseded)
        path.write_text("".join(json.dumps(r, ensure_ascii=False) + "\n" for r in keep), encoding="utf-8")
    print(",".join(todo))


if __name__ == "__main__":
    main()
