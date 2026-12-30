#!/usr/bin/env python3
"""Writes the archive for the SVG test with the files of web-platform-tests: each file that has a second one, which has to look the same. See readme.md.

  python3 -I eng/svg/pack_wpt.py <wpt>

It only reads the files. The archive is the same, byte by byte, for the same files and the same version of zlib.
"""
import collections, pathlib, posixpath, re, sys, zipfile

OUTPUT = pathlib.Path(__file__).resolve().parent.parent.parent / "src/XenoAtom.Drawing.Testing/Svg/Suite/wpt.zip"
FOLDERS = ["svg", "css/css-masking", "css/filter-effects"]
FONT = "fonts/Ahem.ttf"

# Why a file is left out: the first that applies, to the file or to its reference
REASONS = [
    ("Scripts", r"<(\w+:)?script|\son\w+\s*="),
    ("Animations", r"<(\w+:)?(animate\w*|set)\b|@keyframes|animation\s*:"),
    ("HTML in the file", r"<(\w+:)?foreignObject|<(html|h|xhtml):(div|img|iframe|canvas|video|span|p|body|object|embed)\b"),
    ("Names that the server of the tests fills in", r"\{\{"),
]

def find_reason(text):
    return next((reason for reason, pattern in REASONS if re.search(pattern, text)), None)

def read(path):
    return re.sub(r"<!--.*?-->", "", path.read_text("utf-8", "replace"), flags=re.S)

def resolve(name, link):
    """The path of a link in the archive. One that starts with / begins at the root of the server."""
    return posixpath.normpath(link[1:] if link.startswith("/") else posixpath.join(posixpath.dirname(name), link))

def main():
    root = pathlib.Path(sys.argv[1])
    counts, tests, files = collections.Counter(), [], {FONT}
    for path in sorted(path for folder in FOLDERS for path in (root / folder).rglob("*.svg")):
        name, text = path.relative_to(root).as_posix(), read(path)
        links = [dict(re.findall(r"(rel|href)\s*=\s*[\"']([^\"']*)", tag)) for tag in re.findall(r"<(?:\w+:)?link\b[^>]*>", text)]
        links = [link for link in links if link.get("rel") in ("match", "mismatch") and "href" in link]
        if not links:
            continue
        kind, reference = links[0]["rel"], resolve(name, links[0]["href"])
        reason = find_reason(text)
        if reason is None and not reference.endswith(".svg"):
            reason = "A reference that is HTML"
        if reason is None and not (root / reference).is_file():
            reason = "A reference that does not exist"
        reason = reason or find_reason(read(root / reference))
        counts[reason] += 1
        if reason is None:
            tests.append(f"{kind} {name} {reference}")
            files |= {name, reference}
            for file in (name, reference):
                images = {resolve(file, link) for link in re.findall(r"href\s*=\s*[\"']([^\"'#:]+\.(?:png|jpe?g))[\"']", read(root / file))}
                files |= {image for image in images if (root / image).is_file()}
    with zipfile.ZipFile(OUTPUT, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        archive.writestr(zipfile.ZipInfo("tests.txt"), "\n".join(tests) + "\n", zipfile.ZIP_DEFLATED, 9)
        for name in sorted(files):
            archive.writestr(zipfile.ZipInfo(name), (root / name).read_bytes(), zipfile.ZIP_DEFLATED, 9)
    print(f"{OUTPUT.name}: {counts.pop(None)} tests, {len(files)} files, {OUTPUT.stat().st_size:,} bytes")
    for reason, count in counts.most_common():
        print(f"| {reason} | {count} |")

main()
