"""Safely extract the external evaluation package (a JSON object {"files": {name: content}} saved as .txt).

Guarantees:
- never executes anything from the package; it only decodes JSON and writes text bytes;
- writes only plain file names directly inside the destination folder (no paths, no "..", no drive letters);
- never overwrites silently: an existing file with identical bytes is reported "unchanged", a different one aborts
  the run unless --overwrite is given explicitly;
- content is written byte-for-byte as UTF-8 (no newline translation), then read back and hashed;
- writes package-manifest.json (SHA-256 of the source and of every extracted file) next to the destination folder.

Usage (repo root):  python -I evaluation/tools/extract_package.py <source.txt> [--dest evaluation/package] [--overwrite]
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import sys
from datetime import datetime, timezone
from pathlib import Path

SAFE_NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,120}$")


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def load_package(source: Path) -> tuple[bytes, dict[str, str]]:
    raw = source.read_bytes()
    document = json.loads(raw.decode("utf-8"))
    if not isinstance(document, dict) or set(document) != {"files"} or not isinstance(document["files"], dict):
        raise SystemExit("Package must be a JSON object with exactly one key 'files' (a name -> content mapping).")
    files = document["files"]
    for name, content in files.items():
        if not isinstance(name, str) or not SAFE_NAME.fullmatch(name) or name in {".", ".."} or ".." in name:
            raise SystemExit(f"Refusing unsafe file name: {name!r}")
        if not isinstance(content, str):
            raise SystemExit(f"Content of {name!r} is not a string.")
    return raw, files


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("source", type=Path)
    parser.add_argument("--dest", type=Path, default=Path(__file__).resolve().parents[1] / "package")
    parser.add_argument("--overwrite", action="store_true", help="replace files whose content differs (never the default)")
    args = parser.parse_args()

    raw, files = load_package(args.source)
    dest = args.dest.resolve()
    dest.mkdir(parents=True, exist_ok=True)

    plan: list[tuple[str, Path, bytes, str]] = []
    for name in sorted(files):
        target = (dest / name).resolve()
        if target.parent != dest:
            raise SystemExit(f"Refusing to write outside {dest}: {name!r}")
        data = files[name].encode("utf-8")
        if target.exists():
            existing = target.read_bytes()
            if existing == data:
                plan.append((name, target, data, "unchanged"))
                continue
            if not args.overwrite:
                raise SystemExit(f"{target} exists with different content; nothing was written. Use --overwrite deliberately.")
            plan.append((name, target, data, "overwritten"))
        else:
            plan.append((name, target, data, "created"))

    manifest_files = {}
    for name, target, data, action in plan:
        if action != "unchanged":
            mode = "wb" if action == "overwritten" else "xb"
            with open(target, mode) as handle:
                handle.write(data)
        written = target.read_bytes()
        if written != data:
            raise SystemExit(f"Read-back mismatch for {name}")
        manifest_files[name] = {"sha256": sha256(written), "bytes": len(written), "action": action}
        print(f"{action:11} {name}  {sha256(written)[:16]}  {len(written)} bytes")

    manifest = {
        "source": {"name": args.source.name, "sha256": sha256(raw), "bytes": len(raw)},
        "extractedAt": datetime.now(timezone.utc).isoformat(timespec="seconds"),
        "destination": dest.name,
        "fileCount": len(manifest_files),
        "files": manifest_files,
    }
    manifest_path = dest.parent / "package-manifest.json"
    if manifest_path.exists() and not args.overwrite:
        previous = json.loads(manifest_path.read_text(encoding="utf-8"))
        if previous.get("source", {}).get("sha256") != manifest["source"]["sha256"]:
            raise SystemExit(f"{manifest_path} describes a different source; use --overwrite deliberately.")
        manifest["extractedAt"] = previous.get("extractedAt", manifest["extractedAt"])
        for name, entry in manifest["files"].items():
            entry["action"] = previous.get("files", {}).get(name, {}).get("action", entry["action"])
    manifest_path.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"source sha256 {manifest['source']['sha256']}; {len(manifest_files)} files; manifest -> {manifest_path.name}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
