"""Offline checks for the bilingual README, support links, version, local docs and funding."""
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
EN = ROOT / "README.md"
UK = ROOT / "README.uk.md"


def fail(message: str) -> None:
    print("README CHECK FAILED: " + message, file=sys.stderr)
    raise SystemExit(1)


project = ET.parse(ROOT / "src/Sunmeat.Synapse.Package/Sunmeat.Synapse.Package.csproj")
version = project.findtext(".//Version")
package_id = project.findtext(".//PackageId")
if (package_id, version) != ("Sunmeat.Synapse", "1.0.0"):
    fail("Unexpected root package or version.")
readmes = {"README.md": EN, "README.uk.md": UK}
texts = {name: path.read_text(encoding="utf-8") for name, path in readmes.items()}
required_common = [
    "https://raw.githubusercontent.com/sunmeat/synapse/main/docs/synapse.png",
    "https://sunmeat.dev/support",
    "https://www.patreon.com/sunmeat",
    "https://send.monobank.ua/2YRyvEGWAn",
    "https://github.com/sunmeat/synapse",
    "1.0.0",
    "NuGet",
]
# Language-specific required headings keep translation parity reviewable without claiming identical prose.
required = {
    "README.md": {
        "headings": ["## Why Synapse", "## Install", "## Offline quick start", "## Provider setup",
                     "## Using an existing IChatClient", "## Chat and streaming", "## Structured output",
                     "## Tools", "## Embeddings", "## Model capabilities", "## Routing and fallback",
                     "## Privacy", "## Cost and budget", "## Prompt templates", "## Sessions", "## Cache",
                     "## Model comparison", "## Dependency injection", "## Diagnostics", "## Testing",
                     "## Available packages", "## Compatibility", "## Security", "## Limitations",
                     "## Benchmarks", "## Documentation", "## Ecosystem", "## ❤️ Support the project"],
        "other": "[Українська](https://github.com/sunmeat/synapse/blob/main/README.uk.md)",
        "switches": ["One API. Every intelligence."],
    },
    "README.uk.md": {
        "headings": ["## Чому Synapse", "## Встановлення", "## Офлайн-швидкий старт", "## Налаштування постачальника",
                     "## Використання наявного IChatClient", "## Чат і потокове отримання", "## Структурована відповідь",
                     "## Виклик інструментів", "## Embeddings", "## Можливості моделей",
                     "## Маршрутизація та резервний постачальник", "## Приватність", "## Вартість і обмеження бюджету",
                     "## Шаблони запитів", "## Сесії", "## Кеш", "## Порівняння моделей",
                     "## Впровадження залежностей", "## Діагностика", "## Тестування", "## Доступні пакети",
                     "## Сумісність", "## Безпека", "## Обмеження", "## Бенчмарки", "## Документація",
                     "## Екосистема", "## ❤️ Підтримайте проєкт"],
        "other": "[English](https://github.com/sunmeat/synapse/blob/main/README.md)",
        "switches": ["Один API. Увесь інтелект."],
    },
}
package_ids = ["Sunmeat.Synapse"]
for name, text in texts.items():
    if not text.startswith("![") or "\n# Sunmeat.Synapse\n" not in text[:400]:
        fail(f"{name}: logo/title must be at the top.")
    for value in required_common + [required[name]["other"]] + required[name]["switches"]:
        if value not in text:
            fail(f"{name}: missing required phrase/link {value!r}.")
    for heading in required[name]["headings"]:
        if heading not in text:
            fail(f"{name}: missing required heading {heading!r}.")
    for package in package_ids:
        if f"dotnet add package {package} --version {version}" not in text:
            fail(f"{name}: missing install command for {package}.")
    if "dotnet add package Sunmeat.Synapse." in text:
        fail(f"{name}: separate Sunmeat.Synapse.* package install commands are not allowed.")
    for line in text.splitlines():
        if "dotnet add package " in line:
            stripped = line.strip()
            if not stripped.startswith("dotnet add package Sunmeat.Synapse"):
                fail(f"{name}: unexpected package install command: {stripped}")
    prose = re.sub(r"(?ms)^```.*?^```", "", text)
    if re.search(r"</?(?:img|div|span|br|p|details|table|a)\b", prose, re.IGNORECASE):
        fail(f"{name}: raw HTML is not allowed outside fenced code.")
    if re.search(r"\bsk-[A-Za-z0-9]{20,}\b|\bgh[pousr]_[A-Za-z0-9]{20,}\b|\bAKIA[0-9A-Z]{16}\b", text):
        fail(f"{name}: possible credential pattern found.")
    if "no mandatory" not in text.lower() and "без обов'язкового" not in text.lower():
        fail(f"{name}: missing optionality statement.")
    # Check links to repository-local docs/examples actually exist.
    for url in re.findall(r"https://github\.com/sunmeat/synapse/(?:blob|tree)/main/([^)\s#]+)", text):
        candidate = ROOT / url.rstrip("/")
        if not candidate.exists():
            fail(f"{name}: repository-local link target does not exist: {url}")
    # Provider matrix must not overclaim live verification.
    if not re.search(r"not[ -]live|не тестовано вживу|живі тести не проводились", text, re.IGNORECASE):
        fail(f"{name}: live-verification scope is not disclosed.")

funding = (ROOT / ".github/FUNDING.yml").read_text(encoding="utf-8").strip()
expected_funding = "patreon: sunmeat\ncustom: https://send.monobank.ua/2YRyvEGWAn"
if funding != expected_funding:
    fail("FUNDING.yml must contain exactly the Patreon handle and Monobank custom link.")

# Parallel EN/UK docs tree (logo images and existing guide were replaced by the complete reference set).
docs = ROOT / "docs"
english_docs = {p.relative_to(docs).as_posix() for p in docs.rglob("*.md")
                if "uk" not in p.relative_to(docs).parts and "raw" not in p.relative_to(docs).parts}
uk_docs = {p.relative_to(docs / "uk").as_posix() for p in (docs / "uk").rglob("*.md")
           if "raw" not in p.relative_to(docs / "uk").parts}
if english_docs != uk_docs:
    fail(f"docs/docs/uk mismatch: only-EN={sorted(english_docs - uk_docs)[:5]} only-UK={sorted(uk_docs - english_docs)[:5]}")
if len(english_docs) < 40:
    fail("Expected the complete reference documentation set (at least 40 pages per language).")
for relative in english_docs:
    en = (docs / relative).read_text(encoding="utf-8")
    uk = (docs / "uk" / relative).read_text(encoding="utf-8")
    if len(en.strip()) < 120 or len(uk.strip()) < 120:
        fail(f"Documentation page is too short or empty: {relative}")
    if "dotnet add package Sunmeat.Synapse." in en or "dotnet add package Sunmeat.Synapse." in uk:
        fail(f"Documentation still instructs installing a separate module package: {relative}")
    if sum(1 for line in en.splitlines() if line.startswith("#")) < 1 or sum(1 for line in uk.splitlines() if line.startswith("#")) < 1:
        fail(f"Documentation page is missing headings: {relative}")

print("English/Ukrainian README, funding, documentation parity and offline link checks passed.")
