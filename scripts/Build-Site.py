"""Validate the listing and render a clean Pages artifact from public inputs."""
import hashlib
import json
from pathlib import Path
import re
import shutil
import sys

ROOT = Path(__file__).resolve().parents[1]
SITE = ROOT / "site"
DATABASE = ROOT / "database"
HASH = re.compile("[0-9a-f]{64}")
PRODUCT = re.compile(
    r"https://(?:www\.vrcarena\.com/assets/[\w.-]+|(?:github|jinxxy)\.com/[\w.-]+/[\w.-]+"
    r"|rycia-soulblight\.net/shop/[\w-]+|www\.artbyneffertity\.com/store/(?:vr/)?[\w.-]+"
    r"|booth\.pm/items/[0-9]{1,18}|(?:[\w-]+\.)?gumroad\.com/l/[\w.-]+"
    r"|gum\.co/[\w.-]+|[\w-]+\.itch\.io/[\w.-]+)", re.ASCII
)


def unique(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError("Duplicate JSON key")
    return result


def load(path):
    if path.is_symlink() or not path.is_file():
        raise ValueError(f"Unexpected file {path}")
    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique)


def read_records():
    records = {}
    for path in sorted(DATABASE.iterdir()):
        key = path.stem
        if path.suffix != ".json" or not HASH.fullmatch(key) or path.stat().st_size > 32768:
            raise ValueError(f"Invalid database file {path.name}")
        row = load(path)
        if not isinstance(row, dict) or set(row) != {"links", "linkedHashes"}:
            raise ValueError(f"Unexpected fields in {key}")
        urls, peers = row["links"], row["linkedHashes"]
        if (not isinstance(urls, list) or not 1 <= len(urls) <= 12
                or any(not isinstance(u, str) or len(u) > 1024 or not PRODUCT.fullmatch(u)
                       or set(u.split("/")) & {".", ".."} for u in urls)
                or len(set(map(str.lower, urls))) != len(urls)):
            raise ValueError(f"Invalid or duplicate public link in {key}")
        if (not isinstance(peers, list) or len(peers) > 128 or key in peers
                or any(not isinstance(h, str) or not HASH.fullmatch(h) for h in peers)
                or len(set(peers)) != len(peers)):
            raise ValueError(f"Invalid version list in {key}")
        records[key] = row
    for key, row in records.items():
        group = {key, *row["linkedHashes"]}
        for peer in row["linkedHashes"]:
            if (peer not in records or records[peer]["links"] != row["links"]
                    or set(records[peer]["linkedHashes"]) != group - {peer}):
                raise ValueError(f"Conflicting or missing version for {key}")
    if not records:
        raise ValueError("Empty database")
    return records


def write_directory(destination):
    records = read_records()
    prefixes = "".join(p + "\n" for p in sorted({key[:12] for key in records}))
    if len(prefixes) > 1 << 20:
        raise ValueError("Prefix index exceeds Toolbox limit")
    target = destination / "package-links"
    target.mkdir()
    for key in records:
        shutil.copyfile(DATABASE / (key + ".json"), target / (key + ".json"))
    (target / "prefixes.txt").write_bytes(prefixes.encode("ascii"))
    # The 1.5 reader rejects an entire response if a single provider is unknown.
    legacy = {}
    for key, row in records.items():
        urls = [u for u in row["links"] if not u.startswith(("https://www.vrcarena.com/", "https://github.com/"))]
        if urls:
            legacy[key] = urls
    payload = json.dumps(legacy, separators=(",", ":")).encode("ascii")
    if len(payload) > 4 << 20:
        raise ValueError("Legacy index exceeds Toolbox limit")
    (destination / "package-links.json").write_bytes(payload)
    print(f"Validated {len(records)} package records")


def write_listing(destination):
    if any(p.is_symlink() for p in SITE.rglob("*")):
        raise ValueError("Links are not allowed in the site")
    listing = load(SITE / "index.json")
    domain = (SITE / "CNAME").read_text(encoding="ascii").strip()
    base = "https://" + domain
    if (domain != "vpm.rycia-soulblight.net" or listing["url"] != base + "/index.json"
            or listing["id"] != "com.rycia.vpm" or listing["name"] != "Rycia"
            or set(listing["packages"]) != {"com.rycia.toolbox", "com.rycia.packageexporter", "com.rycia.minitools"}):
        raise ValueError("Unexpected listing, domain or package")
    files = ["index.html", "index.json", "listing.css", "listing.js", "cyber-running.webp"]
    for package, entry in listing["packages"].items():
        versions = entry["versions"]
        if not versions:
            raise ValueError(f"Empty listing for {package}")
        for version, info in versions.items():
            if (not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version)
                    or info["name"] != package or info["version"] != version
                    or not HASH.fullmatch(info["zipSHA256"])):
                raise ValueError(f"Invalid release {package} {version}")
            tag = f"{package}-{version}"
            expected = f"https://github.com/Rycia/vpm/releases/download/{tag}/{tag}.zip"
            if package != "com.rycia.toolbox" or "ryciaBuild" in info:
                path = f"downloads/{tag}.zip"
                expected = f"{base}/{path}"
                if hashlib.sha256((SITE / path).read_bytes()).hexdigest() != info["zipSHA256"]:
                    raise ValueError(f"Checksum mismatch for {tag}")
                files.append(path)
            if info["url"] != expected:
                raise ValueError(f"Unexpected download URL for {tag}")
    for name in files:
        (destination / name).parent.mkdir(exist_ok=True)
        shutil.copyfile(SITE / name, destination / name)


if __name__ == "__main__":
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "dist" / "pages"
    out.mkdir(parents=True, exist_ok=False)
    write_listing(out)
    write_directory(out)
