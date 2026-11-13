"""Apply reviewed ID|French drafts to the source-keyed website catalog."""
from pathlib import Path
import json
import re
import sys

root = Path(__file__).resolve().parent
sources = json.loads((root / "translation-sources.json").read_text(encoding="utf-8"))
catalog_path = root.parent.parent / "server/CppPilot.Cloud/Site.fr.json"
catalog = json.loads(catalog_path.read_text(encoding="utf-8"))
slots = lambda text: sorted(re.findall(r"\{\d+\}", text))
for filename in sys.argv[1:]:
    for line in Path(filename).read_text(encoding="utf-8").splitlines():
        if not line.strip() or line.startswith("#"):
            continue
        number, french = line.split("|", 1)
        source = sources[int(number)]["source"]
        if slots(source) != slots(french):
            raise ValueError(f"Placeholder mismatch at {number}: {slots(source)} != {slots(french)}")
        catalog[source] = french

# Reuse translations for purely presentational wrappers and plain-text schema variants.
for _ in range(4):
    for row in sources:
        source = row["source"]
        if source in catalog:
            continue
        if source.endswith(" | CppPilot") and source[:-11] in catalog:
            catalog[source] = catalog[source[:-11]] + " | CppPilot"
            continue
        wrapped = re.fullmatch(r"((?:\{\d+\})+)([^{}]+)((?:\{\d+\})+)", source)
        if wrapped and wrapped[2] in catalog:
            catalog[source] = wrapped[1] + catalog[wrapped[2]] + wrapped[3]
            continue
        if not slots(source):
            for key, value in list(catalog.items()):
                if re.sub(r"\{\d+\}", "", key).strip() == source:
                    catalog[source] = re.sub(r"\{\d+\}", "", value).strip()
                    break

catalog_path.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
missing = [row for row in sources if row["source"] not in catalog]
print(f"{len(sources) - len(missing)}/{len(sources)} source units translated; next missing ID: {missing[0]['id'] if missing else 'none'}")
