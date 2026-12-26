#!/usr/bin/env python3
"""Writes the archive for the SVG test: the files of the test suite of resvg that the reader can understand, now or later. See readme.md.

  python3 -I eng/svg/pack.py <resvg>/crates/resvg/tests/tests

It only reads the files. The archive is the same, byte by byte, for the same files and the same version of zlib.
"""
import collections, hashlib, base64, pathlib, re, sys, zipfile

OUTPUT = pathlib.Path(__file__).resolve().parent.parent.parent / "src/XenoAtom.Drawing.Testing/Svg/Suite/resvg.zip"

# The pictures of the suite that show the logo of SVG, as the start of their SHA-1
LOGOS = {"e74138c5", "ca6816a5"}

# Why a file is left out: the first that applies
REASONS = [
    ("DTD or entities", r"<!DOCTYPE"),
    ("markers", r"<marker\b|\bmarker(-\w+)?\s*[=:]"),
    ("`context-fill`, `context-stroke`", r"context-(fill|stroke)"),
    ("an address on the internet", r"href\s*=\s*[\"']https?:(?!//www\.w3\.org/TR/)"),
    ("GIF, WebP, svgz", r"data:image/(gif|webp)|\.(gif|webp|svgz)[\"']"),
    ("SVG as an image", r"data:image/svg|<(\w+:)?(image|feImage)\b[^>]*\.svg[\"']"),
    ("a link to another SVG or CSS file", r"href\s*=\s*[\"'][^\"'#:]+\.svg|@import\s"),
    ("`icc-color`, `enable-background`", r"icc-color|enable-background"),
    ("the logo of SVG", r"href\s*=\s*[\"'][^\"'#:]*resources/"),
]

# What a text needs that is a layout of its own, and not only a font
LAYOUT = (r"<(textPath|tref)\b|<(text|tspan)[^>]*\s(rotate|textLength|lengthAdjust)=|<(text|tspan)[^>]*\s(x|y|dx|dy)=\"[^\"]*[ ,][^\"]*\"|baseline|writing-mode|glyph-orientation"
    r"|word-spacing|text-decoration|font-(weight|style|stretch|variant|feature|variation|kerning|optical|size-adjust)|\sfont=|font:\s|direction|unicode-bidi|[\u0590-\uffff\U00010000-\U0010ffff]")

def find_reason(name, text):
    text = re.sub(r"<!--.*?-->|<title>.*?</title>|<desc>.*?</desc>", "", text, flags=re.S)
    if name.startswith("text/") or re.search(r"<(\w+:)?(text|tspan|textPath|tref)\b", text):
        families = {family.strip(" '\"") for family in re.findall(r"font-family\s*[=:]\s*[\"']?([^\";>]*)", text)}
        if families != {"Noto Sans"}:
            return "text in another font than Noto Sans"
        if re.search(LAYOUT, text):
            return "text on a path, in columns, with decorations, with other baselines or with places for its letters"
    for reason, pattern in REASONS:
        if re.search(pattern, text):
            return reason
    for data in re.findall(r"href\s*=\s*[\"']data:[^,]*,([^\"']*)", text):
        data = base64.b64decode(re.sub(r"\s|&#\w+;", "", data) + "===")
        if hashlib.sha1(data).hexdigest()[:8] in LOGOS:
            return "the logo of SVG"
        if b"<svg" in data:
            return "SVG as an image"
    return None

def main():
    root = pathlib.Path(sys.argv[1])
    counts, chosen = collections.Counter(), []
    for path in sorted(root.rglob("*.svg")):
        name = path.relative_to(root).as_posix()
        reason = find_reason(name, path.read_text("utf-8", "replace"))
        counts[reason] += 1
        if reason is None:
            chosen += [path, path.with_suffix(".png")]
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(OUTPUT, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for path in chosen:
            archive.writestr(zipfile.ZipInfo(path.relative_to(root).as_posix()), path.read_bytes(), zipfile.ZIP_DEFLATED, 9)
    print(f"{OUTPUT.name}: {counts.pop(None)} files, {OUTPUT.stat().st_size:,} bytes")
    for reason, count in counts.most_common():
        print(f"| {reason[0].upper() + reason[1:]} | {count} |")

main()
