"""Prepare static translation drafts from public English website copy.

Uses Google's public translation endpoint only at authoring time. Resume from existing
catalogs; validate unit boundaries and placeholders before saving each batch. Review the
resulting copy and run the website's language tests before publishing.
"""
from pathlib import Path
import json
import re
import sys
import time
import urllib.parse
import urllib.request

sys.stdout.reconfigure(encoding="utf-8")
root = Path(__file__).resolve().parents[2] / "server" / "CppPilot.Cloud"
sources = json.loads((root / "Site.fr.json").read_text(encoding="utf-8"))
slots = lambda text: sorted(re.findall(r"\{\d+\}", text))


def translate(text, language):
    query = urllib.parse.urlencode(dict(client="gtx", sl="en", tl=language, dt="t", q=text))
    request = urllib.request.Request("https://translate.googleapis.com/translate_a/single?" + query,
                                     headers={"User-Agent": "CppPilot-Website-Localization/1.0"})
    for attempt in range(5):
        try:
            with urllib.request.urlopen(request, timeout=40) as response:
                data = json.loads(response.read())
            return "".join(item[0] for item in data[0] if item[0])
        except Exception:
            if attempt == 4:
                raise
            time.sleep(2 ** attempt)


for language in sys.argv[1:] or ["de", "it", "es"]:
    if language not in {"de", "it", "es"}:
        raise ValueError(language)
    target = root / f"Site.{language}.json"
    catalog = json.loads(target.read_text(encoding="utf-8")) if target.exists() else {}
    missing = [source for source in sources if source not in catalog]
    batches = []
    batch = []
    size = 0
    for source in missing:
        if size + len(source) > 3200 and batch:
            batches.append(batch)
            batch = []
            size = 0
        batch.append(source)
        size += len(source) + 16
    if batch:
        batches.append(batch)
    for number, batch in enumerate(batches, 1):
        payload = "\n".join(f"[U{index:04d}] {source}" for index, source in enumerate(batch))
        translated = translate(payload, language)
        chunks = re.split(r"\[U(\d{4})\]\s*", translated)
        entries = {int(chunks[i]): chunks[i + 1].strip() for i in range(1, len(chunks) - 1, 2)}
        for index, source in enumerate(batch):
            value = entries.get(index, "")
            if not value or slots(source) != slots(value):
                value = translate(source, language).strip()
            if slots(source) != slots(value):
                masked = re.sub(r"\{(\d+)\}", lambda m: f"ZXPH{int(m[1]):04d}XZ", source)
                value = translate(masked, language).strip()
                value = re.sub(r"ZXPH\s*(\d{4})\s*XZ", lambda m: "{" + str(int(m[1])) + "}", value, flags=re.I)
            if not value or slots(source) != slots(value):
                raise ValueError(f"{language}: invalid placeholders: {source!r} => {value!r}")
            catalog[source] = value
        target.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"{language}: {len(catalog)}/{len(sources)} units; batch {number}/{len(batches)}", flush=True)
        time.sleep(0.3)
