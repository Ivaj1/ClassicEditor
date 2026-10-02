"""Builds the VCC repository listing from the GitHub releases of this repository.

Every published release must have the package zip (package.json at its root) and that package.json as assets, as the
Release workflow uploads them. Writes <out>/index.json (the listing VCC reads) and <out>/index.html (an install page).
Uses only the Python standard library.
"""
import hashlib
import html
import json
import os
import re
import sys
import urllib.request

LISTING_NAME = "Ivaj's Packages"
LISTING_ID = "com.ivaj.vpm"
AUTHOR = "Ivaj"

out_dir = sys.argv[1] if len(sys.argv) > 1 else "Website"
repository = os.environ["REPOSITORY"]
token = os.environ.get("GITHUB_TOKEN", "")
owner, repo = repository.split("/")
listing_url = f"https://{owner.lower()}.github.io/{repo}/index.json"


def get(url, accept="application/vnd.github+json"):
    request = urllib.request.Request(url, headers={"Accept": accept, "User-Agent": "build-listing"})
    if token and url.startswith("https://api.github.com/"):
        request.add_header("Authorization", f"Bearer {token}")
    with urllib.request.urlopen(request) as response:
        return response.read()


def releases():
    page = 1
    while True:
        batch = json.loads(get(f"https://api.github.com/repos/{repository}/releases?per_page=100&page={page}"))
        if not batch:
            return
        yield from batch
        page += 1


packages = {}
for release in releases():
    if release.get("draft"):
        continue

    assets = {asset["name"]: asset for asset in release.get("assets", [])}
    manifest_asset = assets.get("package.json")
    zip_asset = next((a for name, a in assets.items() if name.endswith(".zip")), None)
    if manifest_asset is None or zip_asset is None:
        print(f"Skipping {release['tag_name']}: no package.json / zip asset")
        continue

    manifest = json.loads(get(manifest_asset["browser_download_url"], "application/octet-stream"))
    archive = get(zip_asset["browser_download_url"], "application/octet-stream")
    manifest["url"] = zip_asset["browser_download_url"]
    manifest["zipSHA256"] = hashlib.sha256(archive).hexdigest()

    versions = packages.setdefault(manifest["name"], {"versions": {}})["versions"]
    versions[manifest["version"]] = manifest
    print(f"Added {manifest['name']} {manifest['version']}")

listing = {
    "name": LISTING_NAME,
    "id": LISTING_ID,
    "url": listing_url,
    "author": AUTHOR,
    "packages": packages,
}

os.makedirs(out_dir, exist_ok=True)
with open(os.path.join(out_dir, "index.json"), "w", encoding="utf-8") as f:
    json.dump(listing, f, indent=2, ensure_ascii=False)

# A minimal install page
rows = []
for name, entry in sorted(packages.items()):
    latest = max(entry["versions"].values(), key=lambda m: [int(n) for n in re.findall(r"\d+", m["version"])])
    rows.append(
        f"<li><b>{html.escape(latest.get('displayName', name))}</b> {html.escape(latest['version'])}"
        f"<br><span>{html.escape(latest.get('description', ''))}</span></li>"
    )

page = f"""<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{html.escape(LISTING_NAME)}</title>
<style>
  body {{ font-family: system-ui, sans-serif; max-width: 720px; margin: 40px auto; padding: 0 16px; background: #1e1e1e; color: #ddd; }}
  a.button {{ display: inline-block; padding: 10px 18px; background: #2c5d87; color: #fff; border-radius: 4px; text-decoration: none; margin-right: 8px; }}
  code {{ background: #2b2b2b; padding: 2px 6px; border-radius: 3px; }}
  li {{ margin: 12px 0; }} li span {{ color: #aaa; }}
</style>
</head>
<body>
<h1>{html.escape(LISTING_NAME)}</h1>
<p><a class="button" href="vcc://vpm/addRepo?url={html.escape(listing_url)}">Add to VCC</a>
<a class="button" href="https://github.com/{html.escape(repository)}">GitHub</a></p>
<p>Or add this repository URL in the Creator Companion / ALCOM: <code>{html.escape(listing_url)}</code></p>
<ul>
{chr(10).join(rows)}
</ul>
</body>
</html>
"""
with open(os.path.join(out_dir, "index.html"), "w", encoding="utf-8") as f:
    f.write(page)

print(f"Wrote {out_dir}/index.json with {sum(len(e['versions']) for e in packages.values())} version(s)")
