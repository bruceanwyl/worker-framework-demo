"""Verify the exact seeded demo's durable outputs and dashboard without mutating it."""

from collections import Counter
from pathlib import Path
import argparse
import hashlib
import json


def check(condition: bool, message: str) -> None:
    """Raise a descriptive failure rather than silently skipping a check."""
    if not condition:
        raise ValueError(message)


def verify_worker(root: Path, name: str) -> Counter:
    """Verify one worker's terminal manifests, source digests and actual JSON output."""
    folder = root / name
    manifests = list(folder.glob("*/*/job.json"))
    jobs = [json.loads(path.read_text()) for path in manifests]
    counts = Counter(job["status"] for job in jobs)
    check(
        counts == {"Completed": 2, "Quarantined": 2, "Duplicate": 1},
        f"{name}: unexpected job totals {counts}",
    )
    for path, job in zip(manifests, jobs):
        source = path.parent / "source" / job["originalName"]
        digest = hashlib.sha256(source.read_bytes()).hexdigest()
        check(digest == job["sha256"], f"{name}: source digest mismatch")
        filename, status = job["originalName"], job["status"]
        if filename.startswith("retry-"):
            check(status == "Completed" and job["attempts"] == 3, "Retry did not recover")
            check(any(event["status"] == "Retrying" for event in job["history"]), "No retry history")
        if filename.startswith("fail-"):
            check(status == "Quarantined" and job["attempts"] == 3, "Retry cap not enforced")
        if filename.startswith("invalid-"):
            check(status == "Quarantined" and job["attempts"] == 1, "Invalid file was retried")
        if status == "Duplicate":
            check(job["attempts"] == 0, "Duplicate was unnecessarily transformed")
    outputs = list((folder / "output").glob("*.json"))
    check(len(outputs) == 2, f"{name}: expected two unique outputs")
    for output in outputs:
        envelope = json.loads(output.read_text())
        check(envelope["worker"] == name, "Output worker mismatch")
        check(envelope["sha256"] == output.stem, "Output content key mismatch")
        publishers = [
            job for job in jobs
            if job["id"] == envelope["jobId"] and job["status"] == "Completed"
        ]
        check(len(publishers) == 1, "Output has no unique completed publisher")
    return counts


def main() -> None:
    """Check only the initial ten-file synthetic fixture, before additional inputs."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--data-root", type=Path, default=Path(".data"))
    args = parser.parse_args()
    totals: Counter = Counter()
    for name in ("inventory", "analytics"):
        result = verify_worker(args.data_root, name)
        totals.update(result)
        print(f"{name}: {dict(result)}")
    dashboard = (args.data_root / "dashboard.html").read_text()
    for marker in (
        "What this demo proves", "Architecture layers", "Generic Host",
        "IFileWorker", "Explore the five demo scenarios",
        "Normal input", "Identical content", "Recoverable failure",
        "Invalid input", "Exhausted retry", "Stop &amp; restart",
        "no external side effects or distributed exactly-once guarantee",
    ):
        check(marker in dashboard, f"Dashboard explanation missing: {marker}")
    for label, value in (
        ("Published", totals["Completed"]),
        ("Deduplicated", totals["Duplicate"]),
        ("Quarantined", totals["Quarantined"]),
        ("Retrying", 0),
    ):
        check(f"{label}</span><strong>{value}</strong>" in dashboard, f"Dashboard {label} mismatch")
    print("Verified 10 claims, 4 outputs, 2 duplicates, 4 quarantined files and dashboard totals.")


if __name__ == "__main__":
    main()
