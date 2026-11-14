"""Apply a source-keyed review and write annotated copies of the provided review CSVs.

Original CSV files are never rewritten. Only English sources in those files can be
changed. Corrections are persisted in linguistic_review.json before the existing
editorial pipeline is applied, including the extension's actual localized UI labels.
"""
from pathlib import Path
import csv
import json
import re
import sys
from editorial_audit import apply

sys.stdout.reconfigure(encoding="utf-8")
here = Path(__file__).resolve().parent
root = here.parents[1]
folder = Path(sys.argv[1]) if len(sys.argv) > 1 else root / "artifacts/translation-review"
notes = json.loads((folder / "revision-notes.json").read_text(encoding="utf-8"))
languages = {"fr": "French", "de": "German", "it": "Italian", "es": "Spanish"}
originals = {}
for language in languages:
    with (folder / f"cpppilot-site-{language}.csv").open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream, delimiter=";")
        originals[language] = (reader.fieldnames, list(reader))
sources = {row["English source"] for row in originals["fr"][1]}
slots = lambda text: sorted(re.findall(r"\{\d+\}", text))

# MSBuild property sheets are .props files, not property windows or tabs.
for row in originals["it"][1]:
    if "property sheet" not in row["English source"]:
        continue
    value = row["Italian translation"]
    replacement = value.replace("finestre delle proprietà", "fogli delle proprietà").replace("schede delle proprietà", "fogli delle proprietà")
    if replacement != value:
        notes.setdefault(row["English source"], {})["it"] = [replacement,
            "Une property sheet MSBuild est un fichier de propriétés (.props), pas une fenêtre ni un onglet de l’IDE."]

review_path = here / "linguistic_review.json"
review = json.loads(review_path.read_text(encoding="utf-8"))
for source, translations in notes.items():
    if source not in sources:
        raise ValueError("Source absent from the provided review: " + source)
    for language, (translation, comment) in translations.items():
        if language not in languages or slots(source) != slots(translation):
            raise ValueError("Invalid review: " + source)
        review.setdefault(source, {})[language] = translation
review_path.write_text(json.dumps(review, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
print("Catalog changes:", apply())

output = folder / "reviewed-2026-11-14"
output.mkdir(exist_ok=True)
technical_path = here / "technical_review.json"
technical = json.loads(technical_path.read_text(encoding="utf-8")) if technical_path.exists() else {}
counts = {}
catalogs = {}
for language, name in languages.items():
    catalog = json.loads((root / "server/CppPilot.Cloud" / f"Site.{language}.json").read_text(encoding="utf-8"))
    catalogs[language] = catalog
    fields, rows = originals[language]
    count = 0
    for row in rows:
        source = row["English source"]
        if catalog[source] != row[name + " translation"]:
            count += 1
            row["Proposed correction"] = catalog[source]
            specific = notes.get(source, {}).get(language)
            row["Comment"] = specific[1] if specific else (
                "Terminologie C++ : terme anglais conservé et explicité pour éviter une traduction ambiguë."
                if language in technical.get(source, {}) else
                "Harmonisation avec une correction appliquée au même texte dans un titre, un extrait ou une variante sans balisage.")
    with (output / f"cpppilot-site-{language}.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=fields, delimiter=";")
        writer.writeheader()
        writer.writerows(rows)
    counts[language] = count
with (folder / "cpppilot-site-all-languages.csv").open(encoding="utf-8-sig", newline="") as stream:
    reader = csv.DictReader(stream, delimiter=";")
    fields, rows = reader.fieldnames, list(reader)
for row in rows:
    for language, name in languages.items():
        row[name] = catalogs[language][row["English source"]]
with (output / "cpppilot-site-all-languages.csv").open("w", encoding="utf-8-sig", newline="") as stream:
    writer = csv.DictWriter(stream, fieldnames=fields, delimiter=";")
    writer.writeheader()
    writer.writerows(rows)
print("Annotated corrections:", counts)
(output / "summary.json").write_text(json.dumps({"rows_per_language": len(originals["fr"][1]), "corrections": counts}, indent=2) + "\n", encoding="utf-8")
