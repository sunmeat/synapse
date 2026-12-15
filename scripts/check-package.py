"""Verify the 1.0.0 package set, symbols/metadata, and an isolated consumer install.

All inference in the consumer is synthetic. Restore may contact nuget.org for third-party dependencies.
"""
from pathlib import Path
import os
import re
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parent.parent
FEED = Path(sys.argv[1] if len(sys.argv) > 1 else "artifacts").resolve()
VERSION = "1.0.0"
FRAMEWORKS = ["net8.0", "net9.0", "net10.0", "net11.0"]
DOTNET = os.environ.get("SYNAPSE_DOTNET", "dotnet")
PACKAGES = [
    "Sunmeat.Synapse", "Sunmeat.Synapse.OpenAI", "Sunmeat.Synapse.Anthropic", "Sunmeat.Synapse.Google",
    "Sunmeat.Synapse.XAI", "Sunmeat.Synapse.Ollama", "Sunmeat.Synapse.OpenAICompatible",
    "Sunmeat.Synapse.DependencyInjection", "Sunmeat.Synapse.Testing",
]
EXPECTED_DEPS = {
    "Sunmeat.Synapse": {"Microsoft.Extensions.AI.Abstractions"},
    "Sunmeat.Synapse.OpenAI": {"Sunmeat.Synapse", "OpenAI", "Microsoft.Extensions.AI.OpenAI"},
    "Sunmeat.Synapse.Anthropic": {"Sunmeat.Synapse", "Anthropic"},
    "Sunmeat.Synapse.Google": {"Sunmeat.Synapse", "Google.GenAI"},
    "Sunmeat.Synapse.XAI": {"Sunmeat.Synapse", "Sunmeat.Synapse.OpenAICompatible"},
    "Sunmeat.Synapse.Ollama": {"Sunmeat.Synapse", "Microsoft.Extensions.AI.Abstractions"},
    "Sunmeat.Synapse.OpenAICompatible": {"Sunmeat.Synapse", "OpenAI", "Microsoft.Extensions.AI.OpenAI"},
    "Sunmeat.Synapse.DependencyInjection": {"Sunmeat.Synapse", "Microsoft.Extensions.DependencyInjection.Abstractions"},
    "Sunmeat.Synapse.Testing": {"Sunmeat.Synapse", "Microsoft.Extensions.AI.Abstractions"},
}


def check(condition: bool, message: str) -> None:
    if not condition:
        print("PACKAGE CHECK FAILED: " + message, file=sys.stderr)
        raise SystemExit(1)


def nuspec_for(package: zipfile.ZipFile, package_id: str) -> ET.Element:
    name = package_id + ".nuspec"
    check(name in package.namelist(), f"{package_id}: missing nuspec {name}")
    return ET.fromstring(package.read(name))


check(FEED.is_dir(), f"Artifact feed does not exist: {FEED}")
actual_ids = sorted(path.name for path in FEED.glob("*.nupkg"))
expected_ids = sorted(f"{package_id}.{VERSION}.nupkg" for package_id in PACKAGES)
check(actual_ids == expected_ids, f"Unexpected nupkg set. Expected {expected_ids}, found {actual_ids}")

for package_id in PACKAGES:
    nupkg = FEED / f"{package_id}.{VERSION}.nupkg"
    snupkg = FEED / f"{package_id}.{VERSION}.snupkg"
    check(nupkg.is_file(), f"Missing {nupkg.name}")
    check(snupkg.is_file(), f"Missing {snupkg.name}")
    with zipfile.ZipFile(nupkg) as package:
        names = set(package.namelist())
        nuspec = nuspec_for(package, package_id)
        metadata = nuspec.find("{*}metadata")
        check(metadata is not None, f"{package_id}: nuspec metadata missing")
        check(metadata.findtext("{*}id") == package_id, f"{package_id}: wrong id")
        check(metadata.findtext("{*}version") == VERSION, f"{package_id}: expected version {VERSION}")
        check(nuspec.findtext(".//{*}license") == "MIT", f"{package_id}: wrong license expression")
        for required in ("README.md", "LICENSE", "THIRD-PARTY-NOTICES.md", "synapse.png"):
            check(required in names, f"{package_id}: missing root asset {required}")
        if package_id == "Sunmeat.Synapse":
            check("README.uk.md" in names, "Core package is missing the Ukrainian README")
        libraries = {f"lib/{tfm}/{package_id}.dll" for tfm in FRAMEWORKS} | {f"lib/{tfm}/{package_id}.xml" for tfm in FRAMEWORKS}
        actual_libs = {name for name in names if name.startswith("lib/")}
        check(actual_libs == libraries, f"{package_id}: unexpected/missing lib assets: {sorted(actual_libs ^ libraries)[:8]}")
        check(not any(name.startswith("tests/") or name.lower().endswith(".tests.dll") or name.startswith("runtimes/")
                      for name in names),
              f"{package_id}: unexpected tests or runtime assets")
        dependency_nodes = metadata.findall(".//{*}dependency")
        dependencies = {node.attrib["id"]: node.attrib.get("version", "") for node in dependency_nodes}
        check(set(dependencies) == EXPECTED_DEPS[package_id],
              f"{package_id}: dependency set mismatch {set(dependencies) ^ EXPECTED_DEPS[package_id]}")
        for dep_id, dep_version in dependencies.items():
            if dep_id.startswith("Sunmeat.Synapse"):
                check(dep_version.startswith("[1.0.0") or dep_version == "1.0.0",
                      f"{package_id}: {dep_id} is not pinned to 1.0.0 ({dep_version})")
        # Nuspec and shipped documentation must not carry local absolute paths or recognizable secret canaries.
        for name in names:
            if name.endswith((".nuspec", ".md", ".xml", ".props", ".targets")):
                content = package.read(name)
                for pattern in (rb"C:\\Users\\Alex", rb"sk-[A-Za-z0-9]{20,}", rb"gh[pousr]_[A-Za-z0-9]{20,}", rb"Authorization:\s*Bearer\s+[A-Za-z0-9_\-]{12,}"):
                    check(re.search(pattern, content) is None, f"{package_id}: possible local path/secret pattern in {name}")
    with zipfile.ZipFile(snupkg) as symbols:
        check(nuspec_for(symbols, package_id).findtext(".//{*}id") == package_id, f"{package_id}: symbol id mismatch") if (package_id + ".nuspec") in symbols.namelist() else None
        expected_pdbs = {f"lib/{tfm}/{package_id}.pdb" for tfm in FRAMEWORKS}
        actual_pdbs = {name for name in symbols.namelist() if name.endswith(".pdb")}
        check(actual_pdbs == expected_pdbs, f"{package_id}: unexpected/missing PDBs: {sorted(actual_pdbs ^ expected_pdbs)}")
        for pdb_name in expected_pdbs:
            data = symbols.read(pdb_name)
            check(data.startswith(b"BSJB") and b"raw.githubusercontent.com" in data,
                  f"{package_id}: missing portable Source Link data in {pdb_name}")

with tempfile.TemporaryDirectory(prefix="synapse-channel-") as temporary:
    folder = Path(temporary)
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="synapse-local", value=str(FEED))
    ET.SubElement(sources, "add", key="nuget", value="https://api.nuget.org/v3/index.json")
    mapping = ET.SubElement(config, "packageSourceMapping")
    ET.SubElement(ET.SubElement(mapping, "packageSource", key="synapse-local"), "package", pattern="Sunmeat.Synapse*")
    ET.SubElement(ET.SubElement(mapping, "packageSource", key="nuget"), "package", pattern="*")
    ET.ElementTree(config).write(folder / "NuGet.Config", encoding="utf-8", xml_declaration=True)
    shutil.copyfile(ROOT / "tests/Sunmeat.Synapse.PackageTests/Program.cs", folder / "Program.cs")
    shutil.copyfile(ROOT / "tests/Sunmeat.Synapse.PackageTests/Sunmeat.Synapse.PackageTests.csproj", folder / "PackageTests.csproj")
    env = dict(os.environ, NUGET_PACKAGES=str(folder / "packages"), DOTNET_CLI_TELEMETRY_OPTOUT="1",
               DOTNET_NOLOGO="1")
    subprocess.run([DOTNET, "restore", "--configfile", str(folder / "NuGet.Config"), "--no-http-cache"], cwd=folder, env=env, check=True)
    for package_id in PACKAGES:
        restored = folder / "packages" / package_id.lower() / VERSION / f"{package_id.lower()}.{VERSION}.nupkg"
        check(restored.is_file(), f"{package_id}: local feed package was not restored")
        source = FEED / f"{package_id}.{VERSION}.nupkg"
        check(restored.read_bytes() == source.read_bytes(), f"{package_id}: consumer restored different bytes than local artifact")
    subprocess.run([DOTNET, "run", "--configuration", "Release", "--no-restore", "--disable-build-servers"],
                   cwd=folder, env=env, check=True)
    print("Isolated NuGet consumer: restored all nine 1.0.0 packages from the local feed and PACKAGE_SMOKE_OK printed.")

print("Package metadata, assets, dependencies, symbols/Source Link and isolated install checks passed:")
for package_id in PACKAGES:
    nupkg = FEED / f"{package_id}.{VERSION}.nupkg"
    snupkg = FEED / f"{package_id}.{VERSION}.snupkg"
    print(f"  {nupkg.name}: {nupkg.stat().st_size:,} bytes; {snupkg.name}: {snupkg.stat().st_size:,} bytes")
