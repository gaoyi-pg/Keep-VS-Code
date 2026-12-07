from pathlib import Path
import json
import os
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile

root = Path(__file__).resolve().parents[1]
compiler = Path(os.environ.get("SystemRoot", r"C:\Windows")) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
node = shutil.which("node")
if not compiler.is_file() or not node:
    raise SystemExit("Build on Windows with .NET Framework 4.x and Node.js 18 or later installed.")

subprocess.run([node, "--check", str(root / "src/extension.js")], cwd=root, check=True)
subprocess.run([node, "--test", str(root / "tests/extension.test.js")], cwd=root, check=True)
executable = root / "native/bin/KeepVSCode.exe"
executable.parent.mkdir(parents=True, exist_ok=True)
subprocess.run([
    str(compiler), "/nologo", "/target:winexe", "/platform:anycpu", "/optimize+",
    "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll",
    "/out:" + str(executable), str(root / "native/KeepVSCode.cs")
], cwd=root, check=True)

package = json.loads((root / "package.json").read_text(encoding="utf-8"))
labels = json.loads((root / "package.nls.json").read_text(encoding="utf-8"))
namespace = "http://schemas.microsoft.com/developer/vsx-schema/2011"
ET.register_namespace("", namespace)
manifest = ET.Element("{" + namespace + "}PackageManifest", {"Version": "2.0.0"})
metadata = ET.SubElement(manifest, "Metadata")
ET.SubElement(metadata, "Identity", {
    "Language": "en-US", "Id": package["name"], "Version": package["version"],
    "Publisher": package["publisher"], "TargetPlatform": "win32-x64"
})
ET.SubElement(metadata, "DisplayName").text = package["displayName"]
ET.SubElement(metadata, "Description").text = labels["extension.description"]
ET.SubElement(metadata, "Categories").text = "Other"
properties = ET.SubElement(metadata, "Properties")
for name, value in [
    ("Microsoft.VisualStudio.Code.Engine", package["engines"]["vscode"]),
    ("Microsoft.VisualStudio.Code.ExecutesCode", "true"),
    ("Microsoft.VisualStudio.Services.Links.Source", package["repository"]["url"]),
    ("Microsoft.VisualStudio.Code.LocalizedLanguages", "zh-cn")
]:
    ET.SubElement(properties, "Property", {"Id": name, "Value": value})
installation = ET.SubElement(manifest, "Installation")
ET.SubElement(installation, "InstallationTarget", {"Id": "Microsoft.VisualStudio.Code"})
ET.SubElement(manifest, "Dependencies")
assets = ET.SubElement(manifest, "Assets")
for kind, file in [
    ("Microsoft.VisualStudio.Code.Manifest", "package.json"),
    ("Microsoft.VisualStudio.Services.Content.Details", "README.md"),
    ("Microsoft.VisualStudio.Services.Content.Changelog", "CHANGELOG.md")
]:
    ET.SubElement(assets, "Asset", {
        "Type": kind, "Path": "extension/" + file, "Addressable": "true"
    })

types = ET.Element("Types", {"xmlns": "http://schemas.openxmlformats.org/package/2006/content-types"})
for suffix, mime in [
    ("json", "application/json"), ("js", "application/javascript"),
    ("exe", "application/octet-stream"), ("md", "text/markdown"), ("vsixmanifest", "text/xml")
]:
    ET.SubElement(types, "Default", {"Extension": suffix, "ContentType": mime})

files = [
    "package.json", "package.nls.json", "package.nls.zh-cn.json",
    "README.md", "README.zh-CN.md", "CHANGELOG.md",
    "src/extension.js", "native/bin/KeepVSCode.exe",
    "l10n/bundle.l10n.json", "l10n/bundle.l10n.zh-cn.json"
]
output = root / "dist" / ("keep-vscode-" + package["version"] + "-win32-x64.vsix")
output.parent.mkdir(exist_ok=True)
with zipfile.ZipFile(output, "w", zipfile.ZIP_DEFLATED) as archive:
    archive.writestr("[Content_Types].xml", ET.tostring(types, encoding="utf-8", xml_declaration=True))
    archive.writestr("extension.vsixmanifest", ET.tostring(manifest, encoding="utf-8", xml_declaration=True))
    for name in files:
        archive.write(root / name, "extension/" + name)
with zipfile.ZipFile(output) as archive:
    if archive.testzip():
        raise RuntimeError("VSIX integrity check failed")
print("Built " + str(output))
