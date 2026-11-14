"""Export the website catalogs for review by native speakers.

Writes one CSV per language (UTF-8 with BOM, semicolon-separated, so Excel opens it
directly in European locales) plus a combined file with every language side by side.
Rows are sorted by priority: legal pages first, then product pages, then technical guides.

    python tools/WebsiteLocalization/export_review.py [output-folder]
"""
from pathlib import Path
import csv
import json
import sys

here = Path(__file__).resolve().parent
root = here.parents[1]
catalogs = root / "server" / "CppPilot.Cloud"
output = Path(sys.argv[1]) if len(sys.argv) > 1 else root / "artifacts" / "translation-review"
languages = ["fr", "de", "it", "es"]
names = {"fr": "French", "de": "German", "it": "Italian", "es": "Spanish"}

pages = {}
sources_path = here / "translation-sources.json"
if sources_path.exists():
    for unit in json.loads(sources_path.read_text(encoding="utf-8")):
        pages.setdefault(unit["source"], unit["page"])

review_path = here / "linguistic_review.json"
reviewed = json.loads(review_path.read_text(encoding="utf-8")) if review_path.exists() else {}


def priority(page):
    section = page.strip("/").split("/")[0]
    if section.startswith(("terms", "privacy", "refunds")):
        return "1 Legal"
    if section in ("", "pricing", "get-started", "features", "docs") or section.startswith("search"):
        return "2 Product"
    return "3 Technical"


data = {language: json.loads((catalogs / f"Site.{language}.json").read_text(encoding="utf-8")) for language in languages}
keys = list(data["fr"])
rows = []
for index, source in enumerate(keys):
    if all(data[language][source] == source for language in languages):
        continue  # product names and identifiers
    page = pages.get(source, "")
    level = "1 Legal" if not page and "Merchant of Record" in source else priority(page)
    rows.append((level, page, index, source))
rows.sort()

output.mkdir(parents=True, exist_ok=True)
for language in languages:
    with open(output / f"cpppilot-site-{language}.csv", "w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.writer(stream, delimiter=";")
        writer.writerow(["ID", "Priority", "Page", "English source", f"{names[language]} translation",
                         "Changed in the November 2026 review", "Proposed correction", "Comment"])
        for level, page, index, source in rows:
            changed = "yes" if language in reviewed.get(source, {}) else ""
            writer.writerow([index, level, page, source, data[language][source], changed, "", ""])

with open(output / "cpppilot-site-all-languages.csv", "w", encoding="utf-8-sig", newline="") as stream:
    writer = csv.writer(stream, delimiter=";")
    writer.writerow(["ID", "Priority", "Page", "English source"] + [names[language] for language in languages])
    for level, page, index, source in rows:
        writer.writerow([index, level, page, source] + [data[language][source] for language in languages])

counts = {}
for level, *_ in rows:
    counts[level] = counts.get(level, 0) + 1
print(output, len(rows), "rows", counts)
