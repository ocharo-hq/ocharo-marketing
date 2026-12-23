"""Builds one published app (atlas, wear, blog or catalogue) from isolated export fixtures and checks the artifact.

CI's `Public artifacts` check runs it from the frontend workspace root, after `pnpm install --frozen-lockfile`:

    python3 ../../scripts/check-public-artifact.py atlas

It exercises export packaging and the public pages' script only, never authenticated publication or live content.
"""
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

APPS = ("atlas", "wear", "blog", "catalogue")
LIVE = "https://editorial.example.test"
VERSION = "1.2.3"
SCRIPT_TEST = Path(__file__).resolve().parents[1] / "codebase/ocharo-blog.backend-services/tests/publications.test.mjs"


def home(app: str) -> str:
    return "/" if app == "blog" else f"/{app}/"


def published(app: str) -> str:
    return f"https://{app}.example.test"


def pages(app: str) -> dict[str, str]:
    """Writes an export the way Editorial does: root-relative links, and the live site's address in the metadata."""
    siblings = "".join(f'<a href="{home(name)}">{name}</a>' for name in APPS if name != app)
    enquiry = f'<a class="button" data-live-enquiry href="{LIVE}/catalogue/pieces/jacket/?locale=en#enquiry">Ask</a>'
    page = (
        f'<!doctype html><link rel="canonical" href="{LIVE}{home(app)}">'
        f'<link rel="stylesheet" href="{home(app)}site.css?v=0123456789ab">'
        f'<script type="application/ld+json">{{"url":"{LIVE}{home(app)}"}}</script>'
        f'<title>CI fixture</title><a href="{home(app)}">Home</a>{siblings}<a href="#main">Skip</a>'
        '<img src="/media/cover.webp" srcset="/media/cover-480.webp 480w, /media/cover.webp 1400w" alt="">'
        f'{enquiry if app == "catalogue" else ""}'
        '<small class="app-version" data-app-version title="dev">dev</small>'
    )
    files = {
        "index.html": page,
        "404.html": page,
        home(app).lstrip("/") + "site.css": "body { color: #141416; }",
        "media/cover.webp": "image",
        "media/cover-480.webp": "image",
        "robots.txt": f"User-agent: *\nAllow: /\nSitemap: {LIVE}/sitemap.xml\n",
        "sitemap.xml": f"<urlset><url><loc>{LIVE}{home(app)}</loc></url></urlset>",
        "publication.json": json.dumps({"publication": app, "locale": "en", "baseUrl": LIVE}),
    }
    if app == "blog":
        files["feed.xml"] = '<rss version="2.0"></rss>'
    else:
        files[f"{app}/index.html"] = page
    return files


def build(app: str, files: dict[str, str], command: list[str], **settings: str) -> subprocess.CompletedProcess[str]:
    """Builds the app from an archive of the files, and hands back what the build said."""
    with tempfile.TemporaryDirectory() as directory:
        archive = Path(directory) / "published-fixture.zip"
        with zipfile.ZipFile(archive, "w") as bundle:
            for name, text in files.items():
                bundle.writestr(name, text)
        environment = {name: value for name, value in os.environ.items() if not name.startswith("OCHARO_")}
        environment |= {"OCHARO_EXPORT_ARCHIVE": str(archive), "APP_VERSION": VERSION, **settings}
        if app == "catalogue":
            environment.setdefault("OCHARO_CATALOGUE_LOCALE", "en")
        result = subprocess.run(command, env=environment, capture_output=True, text=True)
        if result.returncode == 0:
            manifest = json.loads((artifact(app) / "build-manifest.json").read_text())
            assert manifest["exportSha256"] == hashlib.sha256(archive.read_bytes()).hexdigest(), manifest
            assert manifest["publication"] == app and manifest["source"] == "published-revisions", manifest
            assert manifest["version"] == VERSION, manifest
        return result


def artifact(app: str) -> Path:
    return Path("apps") / app / "dist"


def check_refusals(app: str) -> None:
    """Every export that would publish something broken, or something else, stops the build with its reason."""
    script = ["python3", "scripts/build-public.py", app]
    good = pages(app)
    other = "wear" if app != "wear" else "atlas"
    broken = {**good, "index.html": good["index.html"].replace("/media/cover.webp", "/media/gone.webp")}
    unplaced = {**good, "publication.json": json.dumps({"publication": app, "locale": "en"})}
    refusals = [
        ("Unsafe export path", {**good, "../outside.html": "x"}, {}),
        ("/index.html -> /media/gone.webp", broken, {}),
        (f"/index.html -> {home(other)}", unplaced, {}),
        ("Public origins must use HTTPS", good, {"OCHARO_PUBLIC_WEAR_URL": "http://wear.example.test"}),
        ("Export has no home page", {name: text for name, text in good.items() if name != "index.html"}, {}),
    ]
    if app == "blog":
        refusals.append(("Choose the Blog", {name: text for name, text in good.items() if name != "feed.xml"}, {}))
    else:
        foreign = {**good, "publication.json": json.dumps({"publication": other})}
        refusals.append(("Export belongs to another publication", foreign, {}))
    if app == "catalogue":
        refusals.append(("language does not match", good, {"OCHARO_CATALOGUE_LOCALE": "uz"}))
    for reason, files, settings in refusals:
        result = build(app, files, script, **settings)
        assert result.returncode != 0 and reason in result.stderr, (reason, result.returncode, result.stderr)

    allowed = build(app, broken, script, OCHARO_ALLOW_UNRESOLVED_LINKS="1")
    assert allowed.returncode == 0 and "/media/gone.webp" in allowed.stderr, allowed.stderr


def check_addresses(app: str, own: str, others: dict[str, str]) -> None:
    """Each address names the host its page is published on; an enquiry always goes to the live site."""
    target = artifact(app)
    for name in ("index.html", "404.html"):
        page = (target / name).read_text()
        assert f'rel="canonical" href="{own}{home(app)}"' in page, page
        assert f'{{"url":"{own}{home(app)}"}}' in page, page
        for sibling, origin in others.items():
            assert f'<a href="{origin}{home(sibling)}">{sibling}</a>' in page, (sibling, page)
        assert f'<a href="{home(app)}">Home</a>' in page, page
        assert re.search(rf'data-app-version title="{VERSION}">{VERSION}</small>', page), page
        live = f'data-live-enquiry href="{LIVE}/catalogue/pieces/jacket/?locale=en#enquiry"'
        assert app != "catalogue" or live in page, page
    assert f"<loc>{own}{home(app)}</loc>" in (target / "sitemap.xml").read_text()
    assert f"Sitemap: {own}/sitemap.xml" in (target / "robots.txt").read_text()


def main(app: str) -> None:
    if app not in APPS:
        raise SystemExit(f"Unknown app {app!r}; expected one of {', '.join(APPS)}")
    check_refusals(app)
    command = ["pnpm", "--filter", f"@ocharomarketing/{app}", "build"]
    siblings = [name for name in APPS if name != app]

    # Without published hosts, the sibling apps are the live site's.
    result = build(app, pages(app), command)
    assert result.returncode == 0, result.stdout + result.stderr
    check_addresses(app, LIVE, {name: LIVE for name in siblings})

    hosts = {f"OCHARO_PUBLIC_{name.upper()}_URL": published(name) for name in APPS}
    result = build(app, pages(app), command, **hosts)
    assert result.returncode == 0, result.stdout + result.stderr
    check_addresses(app, published(app), {name: published(name) for name in siblings})
    print(f"{app}: packaged from the export fixture")


if __name__ == "__main__":
    subprocess.run(["node", "--test", str(SCRIPT_TEST)], check=True)
    for name in sys.argv[1:] or APPS:
        main(name)
