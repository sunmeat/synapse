"""Merge Cobertura reports from all test suites and enforce core line/branch thresholds."""
from pathlib import Path
import os
import re
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
RESULTS = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "TestResults"
LINE_THRESHOLD = float(os.environ.get("SYNAPSE_MIN_LINE_COVERAGE", "0.90"))
BRANCH_THRESHOLD = float(os.environ.get("SYNAPSE_MIN_BRANCH_COVERAGE", "0.90"))
CORE_PREFIX = "Sunmeat.Synapse/"

reports = sorted(RESULTS.rglob("coverage.cobertura.xml"))
if not reports:
    print(f"COVERAGE CHECK FAILED: no coverage.cobertura.xml files under {RESULTS}", file=sys.stderr)
    raise SystemExit(2)

lines: dict[tuple[str, int], int] = {}
branches: dict[tuple[str, int], tuple[int, int]] = {}
for report in reports:
    root = ET.parse(report).getroot()
    for cls in root.findall(".//class"):
        filename = (cls.get("filename") or "").replace("\\", "/")
        if not filename.startswith(CORE_PREFIX) or filename.startswith(CORE_PREFIX + "Sunmeat.Synapse."):
            continue
        for line in cls.findall(".//line"):
            number = int(line.get("number"))
            key = (filename, number)
            lines[key] = max(lines.get(key, 0), int(line.get("hits")))
            match = re.search(r"\((\d+)/(\d+)\)", line.get("condition-coverage") or "")
            if match:
                covered, total = map(int, match.groups())
                previous = branches.get(key, (0, total))
                branches[key] = (max(previous[0], covered), total)

line_covered = sum(1 for hits in lines.values() if hits > 0)
line_total = len(lines)
branch_covered = sum(value[0] for value in branches.values())
branch_total = sum(value[1] for value in branches.values())
line_rate = line_covered / line_total if line_total else 0.0
branch_rate = branch_covered / branch_total if branch_total else 0.0
print(f"Coverage reports: {len(reports)}")
print(f"Core line coverage: {line_covered}/{line_total} = {line_rate:.2%} (minimum {LINE_THRESHOLD:.0%})")
print(f"Core branch coverage: {branch_covered}/{branch_total} = {branch_rate:.2%} (minimum {BRANCH_THRESHOLD:.0%})")
if line_rate < LINE_THRESHOLD or branch_rate < BRANCH_THRESHOLD:
    print("COVERAGE CHECK FAILED: core coverage threshold not met.", file=sys.stderr)
    raise SystemExit(1)
print("Core line and branch coverage thresholds passed.")
