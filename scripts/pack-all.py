"""Build the single Sunmeat.Synapse 1.0.0 package (and its symbols package) plus SHA-256 checksums."""
from pathlib import Path
import hashlib
import os
import subprocess
import sys

ROOT = Path(__file__).resolve().parent.parent
OUT = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else ROOT / "artifacts"
DOTNET = os.environ.get("SYNAPSE_DOTNET", "dotnet")
PROJECT = ROOT / "src" / "Sunmeat.Synapse.Package" / "Sunmeat.Synapse.Package.csproj"
EXPECTED = ["Sunmeat.Synapse.1.0.0.nupkg", "Sunmeat.Synapse.1.0.0.snupkg"]

OUT.mkdir(parents=True, exist_ok=True)
for pattern in ("*.nupkg", "*.snupkg", "SHA256SUMS.txt"):
    for existing in OUT.glob(pattern):
        existing.unlink()

subprocess.run([DOTNET, "pack", str(PROJECT), "-c", "Release", "--no-build", "--no-restore",
                "-o", str(OUT), "--nologo", "-v", "quiet"], check=True)

actual = sorted(path.name for path in list(OUT.glob("*.nupkg")) + list(OUT.glob("*.snupkg")))
if actual != EXPECTED:
    raise SystemExit(f"Expected exactly {EXPECTED}, found {actual}")

lines = []
for name in EXPECTED:
    path = OUT / name
    digest = hashlib.sha256(path.read_bytes()).hexdigest()
    lines.append(f"{digest}  {name}")
    print(f"{name}: {path.stat().st_size:,} bytes; SHA-256 {digest}")
(OUT / "SHA256SUMS.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
print("Packed exactly one NuGet package and one symbols package; wrote SHA256SUMS.txt.")
