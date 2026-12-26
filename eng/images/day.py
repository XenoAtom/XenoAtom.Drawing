#!/usr/bin/env python3
"""Writes samples/Gallery/Images/day.gif: a house during a day, in six frames of 44 x 28 pixels.

The library reads GIF, but does not write it. So this file comes from here: python3 eng/images/day.py
"""
import math
import pathlib
import struct

WIDTH, HEIGHT = 44, 28
BAYER = [[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]
STARS = [(4, 4), (11, 8), (17, 3), (23, 9), (30, 5), (38, 9), (41, 3), (7, 13), (27, 13)]

# The sky from its top to its bottom, far and near hills, the wall, the roof and the window of the house, and the sun or the moon with its place
FRAMES = [
    (["7f8fd8", "f4b3c0", "ffe0ad"], "8a9bb0", "5d8a72", "f3dfd0", "c9605c", "ffd65c", ("fff3c4", 7, 15, 3.4)),
    (["58aaf5", "8fcdff", "d3efff"], "8cc7a4", "55ad66", "fff6e6", "f0665a", "6f9bd8", ("fff08a", 14, 7, 3.4)),
    (["3a97f0", "6cbcff", "b5e2ff"], "84c79a", "4fae5f", "ffffff", "ff6f61", "6f9bd8", ("fff6a8", 25, 5, 3.4)),
    (["5a4299", "e5637f", "ffb765"], "8c5574", "4d5a5c", "f7c4a0", "a8415a", "ffd65c", ("fff0b0", 37, 14, 4.2)),
    (["161c4a", "272f6e", "4a4a94"], "262c5c", "1a2747", "565c8c", "59365c", "ffd65c", ("f4f1dc", 12, 9, 3.4)),
    (["090d2a", "111740", "1e2858"], "151c40", "0f1833", "363d68", "402a4c", "363d68", ("f4f1dc", 31, 6, 3.4)),
]


def draw(frame, palette):
    sky, far, near, wall, roof, window, (light, x0, y0, radius) = frame
    is_night = frame in FRAMES[4:]
    rows = []
    for y in range(HEIGHT):
        row = []
        for x in range(WIDTH):
            place = y / 19 * 2 + (BAYER[y % 4][x % 4] + 0.5) / 16 - 0.5
            color = sky[min(max(round(place), 0), 2)]
            if is_night and (x, y) in STARS:
                color = "dfe4ff"
            if math.hypot(x - x0, y - y0) < radius and not (frame is FRAMES[4] and math.hypot(x - x0 - 2, y - y0 + 1) < radius):
                color = light
            if y > 18 + 2.4 * math.sin(x * 0.16 + 2.2):
                color = far
            if y > 22 + 1.8 * math.sin(x * 0.13 + 0.4):
                color = near
            if 24 <= x <= 32 and 17 <= y <= 23:
                color = wall
            if 11 <= y <= 16 and abs(x - 28) <= y - 11:
                color = roof
            if 26 <= x <= 27 and 19 <= y <= 20 or 29 <= x <= 30 and 19 <= y <= 20:
                color = window
            row.append(palette.setdefault(color, len(palette)))
        rows.extend(row)
    return rows


def compress(pixels, bits):
    """The LZW of GIF, with codes that get longer."""
    clear, end = 1 << bits, (1 << bits) + 1
    codes, size, buffer, count, output = {}, bits + 1, 0, 0, bytearray()

    def write(code):
        nonlocal buffer, count
        buffer |= code << count
        count += size
        while count >= 8:
            output.append(buffer & 255)
            buffer >>= 8
            count -= 8

    write(clear)
    current, following = (pixels[0],), end + 1
    for pixel in pixels[1:]:
        longer = current + (pixel,)
        if longer in codes:
            current = longer
            continue
        write(codes[current] if len(current) > 1 else current[0])
        codes[longer] = following
        if following == 1 << size:
            size += 1
        following += 1
        current = (pixel,)
    write(codes[current] if len(current) > 1 else current[0])
    write(end)
    if count:
        output.append(buffer & 255)
    return bytes(output)


palette = {}
frames = [draw(frame, palette) for frame in FRAMES]
bits = max((len(palette) - 1).bit_length(), 2)
colors = [bytes.fromhex(color) for color in palette] + [bytes(3)] * ((1 << bits) - len(palette))
gif = b"GIF89a" + struct.pack("<HHBBB", WIDTH, HEIGHT, 0xF0 | bits - 1, 0, 0) + b"".join(colors)
gif += b"\x21\xff\x0bNETSCAPE2.0\x03\x01\0\0\0"
for pixels in frames:
    gif += b"\x21\xf9\x04\x04" + struct.pack("<H", 50) + b"\0\0"  # half a second
    gif += b"\x2c" + struct.pack("<HHHHB", 0, 0, WIDTH, HEIGHT, 0) + bytes([bits])
    data = compress(pixels, bits)
    assert len(pixels) < 3500  # So there are never more than 4096 codes
    for start in range(0, len(data), 255):
        part = data[start:start + 255]
        gif += bytes([len(part)]) + part
    gif += b"\0"
gif += b"\x3b"
pathlib.Path(__file__).parents[2].joinpath("samples/Gallery/Images/day.gif").write_bytes(gif)
print(f"day.gif {len(gif)}, {len(palette)} colors")
