"""Pack every packable 1.0.0 project without the solution's non-packable-project warning."""
from pathlib import Path
import os
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parent.parent
OUT = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else ROOT / "artifacts"
DOTNET = os.environ.get("SYNAPSE_DOTNET", "dotnet")
PROJECTS = [
    "Sunmeat.Synapse", "Sunmeat.Synapse.OpenAI", "Sunmeat.Synapse.Anthropic", "Sunmeat.Synapse.Google",
    "Sunmeat.Synapse.XAI", "Sunmeat.Synapse.Ollama", "Sunmeat.Synapse.OpenAICompatible",
    "Sunmeat.Synapse.DependencyInjection", "Sunmeat.Synapse.Testing",
]
OUT.mkdir(parents=True, exist_ok=True)
for existing in OUT.glob("*.nupkg"):
    existing.unlink()
for existing in OUT.glob("*.snupkg"):
    existing.unlink()
for project in PROJECTS:
    path = ROOT / "src" / project / (project + ".csproj")
    subprocess.run([DOTNET, "pack", str(path), "-c", "Release", "--no-build", "--no-restore", "-o", str(OUT), "--nologo", "-v", "quiet"], check=True)
for package in sorted(OUT.glob("*.nupkg")):
    print(f"{package.name}: {package.stat().st_size:,} bytes")
print("Packed 9 packages and 9 symbol packages.")
