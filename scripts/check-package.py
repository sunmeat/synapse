"""Verify the unified Sunmeat.Synapse package and install it in an isolated external consumer."""
from pathlib import Path
import hashlib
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
PACKAGE_ID = "Sunmeat.Synapse"
FRAMEWORKS = ["net8.0", "net9.0", "net10.0", "net11.0"]
DOTNET = os.environ.get("SYNAPSE_DOTNET", "dotnet")
ASSEMBLIES = [
    "Sunmeat.Synapse", "Sunmeat.Synapse.OpenAI", "Sunmeat.Synapse.Anthropic", "Sunmeat.Synapse.Google",
    "Sunmeat.Synapse.XAI", "Sunmeat.Synapse.Ollama", "Sunmeat.Synapse.OpenAICompatible",
    "Sunmeat.Synapse.DependencyInjection", "Sunmeat.Synapse.Testing",
]
EXPECTED_DEPS = {
    "Anthropic": "13.21.0",
    "Google.GenAI": "2.5.0",
    "Microsoft.Extensions.AI.Abstractions": "11.1.0",
    "Microsoft.Extensions.AI.OpenAI": "11.1.0",
    "Microsoft.Extensions.DependencyInjection.Abstractions": "10.0.16",
    "OpenAI": "2.15.0",
}


def check(condition: bool, message: str) -> None:
    if not condition:
        print("PACKAGE CHECK FAILED: " + message, file=sys.stderr)
        raise SystemExit(1)


def nuspec(package: zipfile.ZipFile) -> ET.Element:
    name = PACKAGE_ID + ".nuspec"
    check(name in package.namelist(), f"Missing nuspec {name}")
    return ET.fromstring(package.read(name))


check(FEED.is_dir(), f"Artifact feed does not exist: {FEED}")
all_nuget_files = sorted(path.name for path in list(FEED.glob("*.nupkg")) + list(FEED.glob("*.snupkg")))
expected = [f"{PACKAGE_ID}.{VERSION}.nupkg", f"{PACKAGE_ID}.{VERSION}.snupkg"]
check(all_nuget_files == sorted(expected),
      f"Only one package and one symbols package are allowed. Expected {sorted(expected)}, found {all_nuget_files}")

nupkg = FEED / expected[0]
snupkg = FEED / expected[1]
checksum_file = FEED / "SHA256SUMS.txt"
if checksum_file.is_file():
    checksum_lines = checksum_file.read_text(encoding="utf-8").splitlines()
    check(len(checksum_lines) == 2, "SHA256SUMS.txt must list exactly the nupkg and snupkg")
    for line in checksum_lines:
        digest, name = line.split("  ", 1)
        check(hashlib.sha256((FEED / name).read_bytes()).hexdigest() == digest, f"Checksum mismatch for {name}")

with zipfile.ZipFile(nupkg) as package:
    names = set(package.namelist())
    spec = nuspec(package)
    metadata = spec.find("{*}metadata")
    check(metadata is not None, "nuspec metadata missing")
    check(metadata.findtext("{*}id") == PACKAGE_ID, "Unexpected package id")
    check(metadata.findtext("{*}version") == VERSION, f"Expected version {VERSION}")
    check(metadata.findtext(".//{*}license") == "MIT", "MIT license expression missing")
    check(metadata.findtext("{*}releaseNotes"), "Package release notes missing")
    check(metadata.findtext("{*}readme") == "README.md", "README metadata missing")
    check(metadata.findtext("{*}icon") == "synapse.png", "Icon metadata missing")
    for required in ("README.md", "README.uk.md", "LICENSE", "THIRD-PARTY-NOTICES.md", "CHANGELOG.md", "synapse.png"):
        check(required in names, f"Missing root asset {required}")
    expected_libs = {f"lib/{tfm}/{assembly}.dll" for tfm in FRAMEWORKS for assembly in ASSEMBLIES}
    expected_libs |= {f"lib/{tfm}/{assembly}.xml" for tfm in FRAMEWORKS for assembly in ASSEMBLIES}
    actual_libs = {name for name in names if name.startswith("lib/")}
    check(actual_libs == expected_libs, f"Unexpected/missing lib assets: {sorted(actual_libs ^ expected_libs)[:12]}")
    check(not any("Sunmeat.Synapse.Package" in name for name in names), "Packaging-only assembly leaked into package")
    check(not any(name.startswith(("tests/", "runtimes/")) or name.lower().endswith(".tests.dll") for name in names),
          "Unexpected tests or runtime assets")

    groups = metadata.findall(".//{*}dependencies/{*}group")
    by_framework = {group.attrib.get("targetFramework", ""): group for group in groups}
    check(set(by_framework) == set(FRAMEWORKS), f"Dependency groups must match all four TFMs, found {sorted(by_framework)}")
    for tfm, group in by_framework.items():
        dependencies = {node.attrib["id"]: node.attrib.get("version", "") for node in group.findall("{*}dependency")}
        check(not any(dep.startswith("Sunmeat.Synapse") or dep.startswith("Sunmeat.") for dep in dependencies),
              f"{tfm}: package must not depend on any Sunmeat family package: {dependencies}")
        normal = {key: value for key, value in dependencies.items() if key != "Microsoft.Extensions.DependencyInjection.Abstractions"}
        expected_normal = {key: value for key, value in EXPECTED_DEPS.items() if key != "Microsoft.Extensions.DependencyInjection.Abstractions"}
        check(normal == expected_normal, f"{tfm}: dependency mismatch {normal}")
        if "Microsoft.Extensions.DependencyInjection.Abstractions" in dependencies:
            check(dependencies["Microsoft.Extensions.DependencyInjection.Abstractions"] == EXPECTED_DEPS["Microsoft.Extensions.DependencyInjection.Abstractions"],
                  f"{tfm}: wrong DI abstractions version")
        elif tfm != "net11.0":
            check(False, f"{tfm}: DI abstractions dependency is required")
    for name in names:
        if name.endswith((".nuspec", ".md", ".xml", ".props", ".targets")):
            content = package.read(name)
            for pattern in (rb"C:\\Users\\Alex", rb"sk-[A-Za-z0-9]{20,}", rb"gh[pousr]_[A-Za-z0-9]{20,}", rb"Authorization:\s*Bearer\s+[A-Za-z0-9_\-]{12,}"):
                check(re.search(pattern, content) is None, f"Possible local path/secret pattern in {name}")

with zipfile.ZipFile(snupkg) as symbols:
    check(nuspec(symbols).findtext("{*}metadata/{*}id") == PACKAGE_ID, "Symbols package id mismatch")
    expected_pdbs = {f"lib/{tfm}/{assembly}.pdb" for tfm in FRAMEWORKS for assembly in ASSEMBLIES}
    actual_pdbs = {name for name in symbols.namelist() if name.endswith(".pdb")}
    check(actual_pdbs == expected_pdbs, f"Unexpected/missing PDBs: {sorted(actual_pdbs ^ expected_pdbs)[:12]}")
    for pdb_name in expected_pdbs:
        data = symbols.read(pdb_name)
        check(data.startswith(b"BSJB") and b"raw.githubusercontent.com" in data, f"Missing portable Source Link data in {pdb_name}")

with tempfile.TemporaryDirectory(prefix="synapse-channel-") as temporary:
    folder = Path(temporary)
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="synapse-local", value=str(FEED))
    ET.SubElement(sources, "add", key="nuget", value="https://api.nuget.org/v3/index.json")
    mapping = ET.SubElement(config, "packageSourceMapping")
    ET.SubElement(ET.SubElement(mapping, "packageSource", key="synapse-local"), "package", pattern="Sunmeat.Synapse")
    ET.SubElement(ET.SubElement(mapping, "packageSource", key="nuget"), "package", pattern="*")
    ET.ElementTree(config).write(folder / "NuGet.Config", encoding="utf-8", xml_declaration=True)
    shutil.copyfile(ROOT / "tests/Sunmeat.Synapse.PackageTests/Program.cs", folder / "Program.cs")
    shutil.copyfile(ROOT / "tests/Sunmeat.Synapse.PackageTests/Sunmeat.Synapse.PackageTests.csproj", folder / "PackageTests.csproj")
    env = dict(os.environ, NUGET_PACKAGES=str(folder / "packages"), DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    subprocess.run([DOTNET, "restore", "--configfile", str(folder / "NuGet.Config"), "--no-http-cache"], cwd=folder, env=env, check=True)
    restored = folder / "packages" / "sunmeat.synapse" / VERSION / f"sunmeat.synapse.{VERSION}.nupkg"
    check(restored.is_file(), "The unified package was not restored from the local feed")
    check(restored.read_bytes() == nupkg.read_bytes(), "Consumer restored different bytes than the local artifact")
    sunmeat_dirs = sorted(path.name for path in (folder / "packages").glob("sunmeat.synapse*"))
    check(sunmeat_dirs == ["sunmeat.synapse"], f"Unexpected Sunmeat family packages installed: {sunmeat_dirs}")
    for tfm in FRAMEWORKS:
        subprocess.run([DOTNET, "build", str(folder / "PackageTests.csproj"), "--configuration", "Release",
                        "--framework", tfm, "--no-restore", "--disable-build-servers"], cwd=folder, env=env, check=True)
        runner = os.environ.get("SYNAPSE_DOTNET8", DOTNET) if tfm == "net8.0" else DOTNET
        consumer_dll = folder / "bin" / "Release" / tfm / "PackageTests.dll"
        subprocess.run([runner, str(consumer_dll)], cwd=folder, env=env, check=True)
        print(f"Isolated package consumer passed on {tfm}.")
    print("Isolated NuGet consumer: restored only Sunmeat.Synapse 1.0.0 + third-party dependencies; no Sunmeat.Synapse.* modules required.")

print("Unified package metadata, nine assemblies per TFM, dependencies, Source Link and isolated install checks passed.")
print(f"{nupkg.name}: {nupkg.stat().st_size:,} bytes; {snupkg.name}: {snupkg.stat().st_size:,} bytes")
