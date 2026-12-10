#!/usr/bin/env python3
"""Compare a Sonar export (pur.csv) with the findings page.

Usage:
    python3 scripts/Compare-AnalysisRows.py pur.csv

The export may be pipe-separated (as the owner supplied it) or comma-separated.
For each rule in the export the script prints how many rows the export holds and
whether the findings page lists that rule as closed, open, or not at all. A rule
in the export that the page does not list is a row the page has missed.
"""

from __future__ import annotations

import csv
import io
import pathlib
import re
import sys

PAGE = pathlib.Path("docs/project/sonar-findings-dec2026.md")
RULE = re.compile(r"\b(S\d{3,4}|CA\d{4}|SYSLIB\d{4})\b")


def read_export(path: pathlib.Path) -> list[dict[str, str]]:
    text = path.read_text(encoding="utf-8-sig")
    if "|" in text.splitlines()[0]:
        rows = []
        for line in text.splitlines():
            if not line.strip():
                continue
            cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
            rows.append(cells)
        header, body = rows[0], rows[1:]
    else:
        reader = list(csv.reader(io.StringIO(text)))
        header, body = reader[0], reader[1:]

    index = {name.strip().lower(): position for position, name in enumerate(header)}
    missing = {"rule", "file"} - index.keys()
    if missing:
        raise SystemExit(f"The export has no {sorted(missing)} column.")
    return [dict(zip(header, row)) for row in body if len(row) == len(header)]


def page_status() -> tuple[set[str], set[str]]:
    text = PAGE.read_text(encoding="utf-8")
    closed_part = text.split("## Closed", 1)[1].split("## Open", 1)[0]
    open_part = text.split("## Open", 1)[1].split("## How to", 1)[0]

    def rules(section: str) -> set[str]:
        found: set[str] = set()
        for line in section.splitlines():
            if not line.startswith("|") or line.startswith("| ---") or line.startswith("| Rule"):
                continue
            first_cell = line.split("|")[1]
            found.update(RULE.findall(first_cell))
        return found

    return rules(closed_part), rules(open_part)


def main() -> int:
    if len(sys.argv) != 2:
        print(__doc__)
        return 2

    rows = read_export(pathlib.Path(sys.argv[1]))
    closed, open_rules = page_status()

    counts: dict[str, int] = {}
    files: dict[str, set[str]] = {}
    for row in rows:
        found = RULE.findall(row["Rule"])
        if not found:
            continue
        rule = found[0]
        counts[rule] = counts.get(rule, 0) + 1
        files.setdefault(rule, set()).add(row["File"])

    print(f"{len(rows)} row(s) in the export, {len(counts)} rule(s).")
    print(f"{'RULE':<14}{'ROWS':>5}  {'PAGE':<8}FILES")
    missed = []
    for rule in sorted(counts):
        if rule in closed:
            state = "closed"
        elif rule in open_rules:
            state = "open"
        else:
            state = "missing"
            missed.append(rule)
        print(f"{rule:<14}{counts[rule]:>5}  {state:<8}{', '.join(sorted(files[rule]))}")

    if missed:
        print(f"\nThe page does not list: {', '.join(missed)}")
    else:
        print("\nEvery rule in the export appears on the page.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
