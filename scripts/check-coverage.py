#!/usr/bin/env python3
"""Fail when line coverage, across all .NET test projects, is below a limit: check-coverage.py 80 TestResults"""

import sys
import xml.etree.ElementTree as ET  # nosemgrep: use-defused-xml
from pathlib import Path

limit, folder = float(sys.argv[1]), Path(sys.argv[2])
hits: dict[tuple[str, str], bool] = {}
reports = list(folder.rglob("*.cobertura.xml"))
for report in reports:
    # Our own build wrote this file a moment ago, so it is not hostile input.
    for cls in ET.parse(report).iter("class"):  # nosemgrep: use-defused-xml-parse
        source = cls.get("filename", "").replace("\\", "/")
        if "src/Api/" not in source or "/Migrations/" in source or "/obj/" in source:
            continue
        for line in cls.iter("line"):
            key = (source, line.get("number", ""))
            hits[key] = hits.get(key, False) or line.get("hits") != "0"
if not hits:
    sys.exit(f"No coverage found in {len(reports)} reports")
percent = 100 * sum(hits.values()) / len(hits)
print(f"Line coverage: {percent:.1f}% (limit {limit:g}%)")
sys.exit(percent < limit)
