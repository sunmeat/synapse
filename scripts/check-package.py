"""Verify exactly one installable Synapse package and exercise it from an isolated feed."""

import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parent.parent
FEED = Path(sys.argv[1] if len(sys.argv) > 1 else "artifacts").resolve()
STEM = "Sunmeat.Synapse.1.0.0"
FRAMEWORKS = ["net8.0", "net9.0", "net10.0", "net11.0"]
DOTNET = os.environ.get("SYNAPSE_DOTNET", "dotnet")


def check(condition, message):
    if not condition:
        raise SystemExit(message)


packages = list(FEED.glob("*.nupkg"))
check([p.name for p in packages] == [f"{STEM}.nupkg"], "Expected one installable Sunmeat.Synapse NuGet package.")
with zipfile.ZipFile(packages[0]) as package:
    assets = set(package.namelist())
    nuspec = ET.fromstring(package.read("Sunmeat.Synapse.nuspec"))
    metadata = nuspec.find("{*}metadata")
    check(metadata.findtext("{*}id") == "Sunmeat.Synapse", "Unexpected package ID.")
    check(metadata.findtext("{*}version") == "1.0.0", "Unexpected package version.")
    check(metadata.findtext("{*}license") == "MIT", "Unexpected package license.")
    check({"README.md", "README.uk.md", "LICENSE", "synapse.png"} <= assets, "Missing documentation or logo.")
    libraries = {f"lib/{tfm}/Sunmeat.Synapse.{extension}" for tfm in FRAMEWORKS for extension in ("dll", "xml")}
    check({a for a in assets if a.startswith("lib/")} == libraries, "Unexpected release assemblies or missing XML documentation.")
    dependencies = {dep.attrib["id"] for dep in metadata.findall(".//{*}dependency")}
    check(dependencies == {"Microsoft.Extensions.AI.Abstractions", "Microsoft.Extensions.DependencyInjection.Abstractions"},
          "Unexpected NuGet dependency.")
    check(not any("test" in a.lower() or a.startswith("runtimes/") for a in assets), "Unexpected tests or runtime assets.")

symbols = FEED / f"{STEM}.snupkg"
with zipfile.ZipFile(symbols) as package:
    expected = {f"lib/{tfm}/Sunmeat.Synapse.pdb" for tfm in FRAMEWORKS}
    check({a for a in package.namelist() if a.endswith(".pdb")} == expected, "Incorrect symbol assets.")
    for path in expected:
        data = package.read(path)
        check(data.startswith(b"BSJB") and b"raw.githubusercontent.com" in data, f"Missing portable Source Link metadata in {path}.")

with tempfile.TemporaryDirectory(prefix="synapse-package-") as temp:
    folder = Path(temp)
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="synapse-local", value=str(FEED))
    ET.SubElement(sources, "add", key="nuget", value="https://api.nuget.org/v3/index.json")
    mapping = ET.SubElement(config, "packageSourceMapping")
    ET.SubElement(ET.SubElement(mapping, "packageSource", key="synapse-local"), "package", pattern="Sunmeat.Synapse")
    ET.SubElement(ET.SubElement(mapping, "packageSource", key="nuget"), "package", pattern="*")
    ET.ElementTree(config).write(folder / "NuGet.Config", encoding="utf-8", xml_declaration=True)
    target = os.environ.get("SYNAPSE_SMOKE_TFM", "net10.0")
    check(target in FRAMEWORKS, "Unexpected package smoke framework.")
    (folder / "PackageSmoke.csproj").write_text(
        f"""<Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>{target}</TargetFramework>
      <ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors>
      <NuGetAuditMode>all</NuGetAuditMode></PropertyGroup>
      <ItemGroup>
        <PackageReference Include="Sunmeat.Synapse" Version="[1.0.0]" />
        <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="10.0.11" />
      </ItemGroup>
    </Project>""", encoding="utf-8")
    shutil.copyfile(ROOT / "examples/PackageSmoke/Program.cs", folder / "Program.cs")
    env = dict(os.environ, NUGET_PACKAGES=str(folder / "packages"))
    subprocess.run([DOTNET, "restore", "--configfile", str(folder / "NuGet.Config"), "--no-http-cache"],
                   cwd=folder, env=env, check=True)
    installed = folder / "packages" / "sunmeat.synapse" / "1.0.0" / "sunmeat.synapse.1.0.0.nupkg"
    check(installed.read_bytes() == packages[0].read_bytes(), "The consumer did not restore the package from the isolated feed.")
    subprocess.run([DOTNET, "run", "--configuration", "Release", "--no-restore", "--disable-build-servers"],
                   cwd=folder, env=env, check=True)

print(f"{packages[0].name}: {packages[0].stat().st_size:,} bytes")
print(f"{symbols.name}: {symbols.stat().st_size:,} bytes")
