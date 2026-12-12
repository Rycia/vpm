"""Verify a validation export without extracting it or trusting archive member paths."""
import hashlib
import json
from pathlib import Path
import re
import sys
import tarfile

project = Path(sys.argv[1]).resolve()
output = project / "ValidationOutput"
archive = Path((output / "export-path.txt").read_text(encoding="utf-8-sig"))
expected = set((output / "expected-assets.txt").read_text(encoding="utf-8-sig").splitlines())
files, folders = set(), set()
with tarfile.open(archive, "r:gz") as package:
    members = {m.name: m for m in package.getmembers()}
    for name in members:
        if not name.endswith("/pathname"):
            continue
        path = package.extractfile(members[name]).read().decode("utf-8-sig").rstrip("\0\r\n")
        prefix = name.rsplit("/", 1)[0]
        meta = package.extractfile(members[prefix + "/asset.meta"]).read()
        assert path.startswith("Assets/"), f"External/non-asset entry: {path}"
        assert not path.lower().endswith(".unitypackage"), f"Nested package: {path}"
        source = project / path
        source_meta = Path(str(source) + ".meta").read_bytes()
        guid = re.search(rb"^guid:\s*(\w+)", meta, re.M).group(1)
        assert guid == re.search(rb"^guid:\s*(\w+)", source_meta, re.M).group(1), f"GUID changed: {path}"
        if re.search(rb"^folderAsset:\s*yes", meta, re.M):
            folders.add(path)
        else:
            files.add(path)
            content = package.extractfile(members[prefix + "/asset"]).read()
            assert content == source.read_bytes(), f"Asset bytes changed: {path}"
    assert files == expected, f"Missing: {expected - files}; unexpected: {files - expected}"
report = {"archive": str(archive), "assets": sorted(files), "structural_folders": sorted(folders),
          "sha256": hashlib.sha256(archive.read_bytes()).hexdigest(),
          "exact_asset_set": True, "guids_preserved": True, "source_bytes_preserved": True}
(output / "archive-verified.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
print(json.dumps({"exact_assets": len(files), "structural_folders": len(folders), "guids_preserved": True}))
