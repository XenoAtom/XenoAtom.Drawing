#!/usr/bin/env python3
# Writes the packed fonts for the tests of WOFF and WOFF2. See readme.md.
# usage: pack.py <woff2_compress>, with the package fonttools[woff] 4.69.1 and the tool of https://github.com/google/woff2 at 116d85ce
import os
import shutil
import struct
import subprocess
import sys
import tempfile

from fontTools import subset
from fontTools.ttLib import TTCollection, TTFont
from fontTools.ttLib.tables._g_l_y_f import GlyphCoordinates
from fontTools.ttLib.tables.ttProgram import Program
from fontTools.ttLib.woff2 import WOFF2FlavorData

compress = os.path.abspath(sys.argv[1])
fonts = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../src/XenoAtom.Drawing.Testing/Fonts")
output = os.path.join(fonts, "Packed")


def load(path):
    return TTFont(path, recalcBBoxes=False, recalcTimestamp=False)


def create_features(path):
    """
    A small font with what the other test fonts do not have: instructions, marks for overlaps, points that are far from each other, and widths for only
    some of the glyphs. The left side of each glyph is the one of its outline.
    """
    font = load(os.path.join(fonts, "NotoSansMono.ttf"))
    options = subset.Options(notdef_outline=True, name_IDs=["*"], glyph_names=False, layout_features=["*"])
    subsetter = subset.Subsetter(options)
    subsetter.populate(text="0123456789 !AMQRTgijx@&%\":;=?|{}\u2026")
    subsetter.subset(font)
    glyphs = font["glyf"]
    for i, name in enumerate(font.getGlyphOrder()):
        glyph = glyphs[name]
        if glyph.numberOfContours == 0:
            continue
        if i % 3 == 0 or glyph.isComposite() and i % 2 == 0:
            glyph.program = Program()
            glyph.program.fromBytecode(bytes([0xB0, i, 0x21] * (1 + 11 * i % 90)))  # Push a number, and take it away
        if not glyph.isComposite():
            if i % 4 == 1:
                glyph.flags[0] |= 0x40
            if i % 5 == 2:
                glyph.coordinates = GlyphCoordinates([(x * 9 - 3000, y * 7) for x, y in glyph.coordinates])
                glyph.recalcBounds(glyphs)
    for i, name in enumerate(font.getGlyphOrder()):
        width, _ = font["hmtx"][name]
        font["hmtx"][name] = (width + (i % 7 if i < 40 else 0), getattr(glyphs[name], "xMin", 0))
    font.save(path)
    use_long_offsets(path)


def use_long_offsets(path):
    """Writes the places of the glyphs with 32 bits. fonttools only does this for large fonts."""
    with open(path, "rb") as file:
        data = file.read()
    count = struct.unpack(">H", data[4:6])[0]
    tables = {}
    for i in range(count):
        tag, _, start, length = struct.unpack(">4sIII", data[12 + 16 * i:28 + 16 * i])
        tables[tag] = data[start:start + length]
    offsets = struct.unpack(f">{len(tables[b'loca']) // 2}H", tables[b"loca"])
    tables[b"loca"] = struct.pack(f">{len(offsets)}I", *(2 * offset for offset in offsets))
    tables[b"head"] = tables[b"head"][:50] + b"\0\1" + tables[b"head"][52:]

    directory, body = data[:12], b""
    for tag in sorted(tables):
        table = tables[tag] + bytes(-len(tables[tag]) % 4)
        total = sum(struct.unpack(f">{len(table) // 4}I", table)) & 0xFFFFFFFF
        directory += struct.pack(">4sIII", tag, total, 12 + 16 * count + len(body), len(tables[tag]))
        body += table
    with open(path, "wb") as file:
        file.write(directory + body)


def compress_with_google(source, target):
    with tempfile.TemporaryDirectory() as folder:
        copy = shutil.copy(source, folder)
        subprocess.run([compress, copy], check=True, stdout=subprocess.DEVNULL)
        shutil.copy(os.path.splitext(copy)[0] + ".woff2", target)


features = os.path.join(output, "Features.ttf")
create_features(features)
compress_with_google(features, os.path.join(output, "Features-google.woff2"))

# Every side of a glyph that is the left end of its outline is left out.
font = load(features)
font.flavor = "woff2"
font.flavorData = WOFF2FlavorData(transformedTables={"glyf", "loca", "hmtx"})
font.save(os.path.join(output, "Features-fonttools.woff2"))

font = load(features)
font.flavor = "woff"
font.save(os.path.join(output, "Features-fonttools.woff"))

# Three fonts. The first two share all tables but their names.
collection = TTCollection()
collection.fonts = [load(features), load(features), load(os.path.join(fonts, "NotoSansHebrew.ttf"))]
for name in collection.fonts[1]["name"].names:
    if name.nameID == 1:
        name.string = "Second"
with tempfile.TemporaryDirectory() as folder:
    path = os.path.join(folder, "Collection.ttc")
    collection.save(path, shareTables=True)
    compress_with_google(path, os.path.join(output, "Collection-google.woff2"))

for name in sorted(os.listdir(output)):
    print(name, os.path.getsize(os.path.join(output, name)))
