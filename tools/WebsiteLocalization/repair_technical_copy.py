"""Re-translate draft units that changed a product name or a C++ identifier."""
from pathlib import Path
import json
import re
import sys
import urllib.parse
import urllib.request

sys.stdout.reconfigure(encoding="utf-8")
root = Path(__file__).resolve().parents[2] / "server" / "CppPilot.Cloud"
tokens = re.compile(r"(?<![\w:])(?:CppPilot|Codex|Claude|OpenAI|Anthropic|Paddle|Visual Studio|MSBuild|vcpkg|CMake|MSVC|BOM|std::[\w:]+|unique_ptr|shared_ptr|move_only_function|typename|size_t|void\*|char\*|extern|inline|const|constexpr|WinMain|main|_ITERATOR_DEBUG_LEVEL|RuntimeLibrary|strcpy|sprintf|operator\[\])(?!\w)")
slots = lambda text: sorted(re.findall(r"\{\d+\}", text))
for language in ["de", "it", "es"]:
    path = root / f"Site.{language}.json"
    catalog = json.loads(path.read_text(encoding="utf-8"))
    repaired = 0
    for source, value in catalog.items():
        terms = list(dict.fromkeys(tokens.findall(source)))
        unchanged = source == value and len(source) > 45
        if not unchanged and all(term in value for term in terms):
            continue
        terms.sort(key=len, reverse=True)
        masked = source
        for index, term in enumerate(terms):
            masked = masked.replace(term, f"ZXTERM{index:04d}XZ")
        query = urllib.parse.urlencode(dict(client="gtx", sl="en", tl=language, dt="t", q=masked))
        with urllib.request.urlopen("https://translate.googleapis.com/translate_a/single?" + query, timeout=40) as response:
            data = json.loads(response.read())
        translated = "".join(item[0] for item in data[0] if item[0]).strip()
        for index, term in enumerate(terms):
            translated = translated.replace(f"ZXTERM{index:04d}XZ", term)
        if slots(source) != slots(translated) or "ZXTERM" in translated:
            raise ValueError((source, translated))
        catalog[source] = translated
        repaired += 1
        path.write_text(json.dumps(catalog, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(language, "technical units repaired:", repaired, flush=True)
