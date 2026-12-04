"""Validate the version, shared links and single install command in both READMEs."""

from pathlib import Path
import re
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parent.parent
project = ET.parse(root / "src/Sunmeat.Synapse/Sunmeat.Synapse.csproj")
version = project.findtext(".//Version")
name = project.findtext(".//PackageId")
for readme in ("README.md", "README.uk.md"):
    text = (root / readme).read_text(encoding="utf-8")
    required = (
        f"dotnet add package {name} --version {version}",
        "https://raw.githubusercontent.com/sunmeat/synapse/main/docs/synapse.png",
        "https://sunmeat.dev/support",
        "https://www.patreon.com/sunmeat",
        "https://send.monobank.ua/2YRyvEGWAn",
    )
    if any(value not in text for value in required):
        raise SystemExit(f"{readme}: missing a required link or the current install command.")
    if any(package != name for package in re.findall(r"dotnet add package (Sunmeat\.\S+)", text)):
        raise SystemExit(f"{readme}: found an unrecognized Sunmeat package install command.")
    prose = re.sub(r"(?ms)^\x60{3}.*?^\x60{3}", "", text)
    if re.search(r"<\/?(?:img|div|span|br|p|details|table)\b", prose, re.IGNORECASE):
        raise SystemExit(f"{readme}: use Markdown instead of raw HTML.")
funding = (root / ".github/FUNDING.yml").read_text(encoding="utf-8")
if "https://sunmeat.dev/support" not in funding:
    raise SystemExit("The funding link is missing.")
print("English and Ukrainian README and funding checks passed.")
