#!/usr/bin/env python3
"""Draws the GPU and CPU charts of site/docs/benchmarks.md, and prints their tables.

    eng/images/benchmarks.py "Apple M4 Pro=m4.md" "GeForce RTX 4070=rtx.md" "Radeon RX 7600 XT=rx.md"
    eng/images/benchmarks.py --cpu "Apple M4=m4-pixels.txt:10" "Ryzen 9 9950X=ryzen-pixels.txt:16"

For GPUs, a number is the time of the fastest of the three renderers of Skia, divided by ours. The time is the one of the processor and of the GPU together.
The last lines also compare with the most exact renderer of Skia. The other two take 4 samples for each pixel. A scene that is missing in a report has no dot
for this GPU, and does not count for its median.

For CPUs (--cpu), each panel compares Skia (one thread) against XenoAtom.Drawing in encoded sRGB with one thread and with the requested thread count, on the same picture again.
"""

import argparse
import math
import re
import statistics
from pathlib import Path
from xml.sax.saxutils import escape

GROUPS = {
    'Interfaces': ['Dashboard', 'List', 'Editor', 'Page', 'Icons', 'Map', 'Moving shapes'],
    'Layers and effects': ['Cut pictures', 'Fading rows', 'Small groups', 'Nested layers', 'Blended cards', 'Shadows', 'Soft icons', 'Blurred window', 'Slanted blur', 'Glass cards'],
    'Web pages': ['Web article', 'Web shop', 'Web tables', 'Web feed', 'Web animations', 'Web game'],
}
SCENES = [scene for scenes in GROUPS.values() for scene in scenes]
PANELS = ['The same picture again', 'Everything changes or moves']
CPU_PANELS = ['One thread', 'Multiple threads']
COLORS = ['#4649d6', '#e0672f', '#0f9b8e']  # Also apart for people who see fewer colors
INK, MUTED, LINE = '#1a2145', '#5f6888', '#e1e4f0'
OURS = ['XenoAtom, Metal', 'XenoAtom']  # On a Mac, both are in the report, and Skia also uses Metal
MOST_EXACT = 'Skia Graphite, exact edges'


def read_table(text, heading):
    names, rows = [], {}
    _, marker, section = text.partition(f'### {heading}\n')
    if not marker:
        raise ValueError(f'missing heading: {heading}')
    for line in section.split('\n#', 1)[0].splitlines():
        cells = [cell.strip() for cell in line.strip('|').split('|')]
        if not line.startswith('|') or len(cells) < 3 or cells[0].startswith('-'):
            continue
        if cells[0] == 'Scene':
            names = cells[2:]
            continue
        values = {name: re.match(r'\**([\d.]+)', cell) for name, cell in zip(names, cells[2:])}
        rows[cells[0], cells[1]] = {name: float(value[1]) for name, value in values.items() if value}
    return rows


def read_ratios(path, skia='Skia'):
    """Returns, for each scene, one number for each panel. It compares with the fastest renderer whose name starts this way."""
    text = Path(path).read_text(encoding='utf-8')
    gpu, processor = read_table(text, 'The scenes: the GPU'), read_table(text, 'The scenes: the processor')

    def ratio(key):
        if key not in gpu or key not in processor:
            return None
        times = {name: gpu[key][name] + processor[key][name] for name in gpu[key] if name in processor[key]}
        fastest = min((time for name, time in times.items() if name.startswith(skia)), default=None)
        return speedup(fastest, next((times[name] for name in OURS if name in times), None))

    result = {}
    for scene in SCENES:
        changed = 'what moves' if (scene, 'what moves') in gpu else 'all'
        result[scene] = ratio((scene, 'nothing')), ratio((scene, changed))
    return result


def speedup(skia, ours):
    # A missing or rounded-to-zero time cannot be plotted on a log scale.
    if skia and ours:
        value = skia / ours
        if value > 0 and math.isfinite(value):
            return value
    return None


def read_cpu_ratios(path, threads):
    """Compares the same picture again in encoded sRGB, using one thread and the requested count."""
    data = {}
    for line in Path(path).read_text(encoding='utf-8').splitlines():
        match = re.match(r'\|\s*([^|]+?)\s*\|\s*([^|]+?)\s*\|\s*Same\s*\|\s*([\d.]+)', line)
        if match:
            data[match[1], match[2]] = float(match[3])
    result = {}
    for scene in SCENES:
        skia = data.get((scene, 'skia, 1'))
        result[scene] = tuple(speedup(skia, data.get((scene, f'encoded, {n}'))) for n in (1, threads))
    if not any(multi for _, multi in result.values()):
        raise ValueError(f'no comparable Same frames with {threads} threads in {path}')
    return result


def format_ratio(value):
    if value is None:
        return '–'
    # Do not turn a narrow win into an apparent tie.
    if value != 1 and round(value, 2) == 1:
        return f'{value:.3f}×'
    return f'{value:.2f}×' if value >= 0.01 else f'{value:.2g}×'


def draw(devices, panels=PANELS, max_tick=110):
    width, left, gap, row, top = 900, 132, 44, 26, 104
    panel = (width - left - gap - 16) / 2
    low, high = math.log10(0.25), math.log10(max_tick)
    parts, y, labels, places = [], top, [], {}
    for group, scenes in GROUPS.items():
        labels.append(f'<text x="0" y="{y + 16}" font-weight="600" fill="{INK}">{group}</text>')
        y += 26
        for scene in scenes:
            places[scene] = y + row / 2
            labels.append(f'<text x="{left - 12}" y="{y + row / 2 + 4.5}" text-anchor="end" fill="{MUTED}">{scene}</text>')
            y += row
        y += 14
    bottom = y - 8

    def x_of(index, value):
        value = min(max(value, 0.25), max_tick)
        return left + index * (panel + gap) + panel * (math.log10(value) - low) / (high - low)

    ticks = [(0.25, '¼'), (0.5, '½'), (1, '1'), (2, '2'), (5, '5'), (10, '10'), (20, '20'), (50, '50'), (100, '100')]
    ticks = [(v, name) for v, name in ticks if v <= max_tick]
    lane_center = (len(devices) - 1) / 2
    # Include the white outline in the lane height, even for coincident results.
    spacing, radius = (8.5, 3.5) if len(devices) == 3 else (12, 5)
    for index, title in enumerate(panels):
        start, one = x_of(index, 0.25), x_of(index, 1)
        parts.append(f'<text x="{start:.1f}" y="60" font-size="15" font-weight="600" fill="{INK}">{escape(title)}</text>')
        parts.append(f'<rect x="{start:.1f}" y="{top - 4}" width="{one - start:.1f}" height="{bottom - top + 4}" fill="#f4f5fb"/>')
        for value, name in ticks:
            x = x_of(index, value)
            parts.append(f'<path d="M{x:.1f} {top - 4}V{bottom}" stroke="{MUTED if value == 1 else LINE}" stroke-width="{1.25 if value == 1 else 1}"/>')
            parts.append(f'<text x="{x:.1f}" y="{top - 12}" text-anchor="middle" font-size="12" fill="{MUTED}">{name}×</text>')
        for scene, y in places.items():
            for lane, ((name, ratios), color) in enumerate(zip(devices.items(), COLORS)):  # Separate lanes, so no dot hides another one
                if scene not in ratios or ratios[scene][index] is None:
                    continue
                value = ratios[scene][index]
                cy = y + spacing * (lane - lane_center)
                parts.append(f'<circle cx="{x_of(index, value):.1f}" cy="{cy:.1f}" r="{radius}" fill="{color}" stroke="#fff" stroke-width="1.5"><title>{scene}, {escape(name)}: {format_ratio(value)}</title></circle>')
        parts.append(f'<text x="{start + 4:.1f}" y="{bottom + 18}" font-size="12" fill="{MUTED}">Skia is faster</text>')
        parts.append(f'<text x="{one + 6:.1f}" y="{bottom + 18}" font-size="12" fill="{MUTED}">XenoAtom.Drawing is faster</text>')
    legend = []
    slot = (width - left) / len(devices)
    for lane, (name, color) in enumerate(zip(devices, COLORS)):
        x = left + lane * slot
        fit = f' textLength="{slot - 32:.1f}" lengthAdjust="spacingAndGlyphs"' if len(name) * 13 > slot - 32 else ''
        legend.append(f'<circle cx="{x + 6:g}" cy="20" r="5.5" fill="{color}"/><text x="{x + 18:g}" y="24.5" fill="{INK}"{fit}>{escape(name)}</text>')
    height = bottom + 30
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="-20 -16 {width + 40} {height + 28:.0f}" font-family="system-ui, -apple-system, Segoe UI, sans-serif" font-size="13">\n'
            f'<rect x="-20" y="-16" width="{width + 40}" height="{height + 28:.0f}" rx="18" fill="#fff"/>\n' + '\n'.join(legend + parts + labels) + '\n</svg>\n')


def print_table(devices, columns):
    names = [escape(column).replace('|', r'\|') for column in columns]
    print('| Scene | ' + ' | '.join(names) + ' |')
    print('| :--- |' + ' ---: |' * len(names))
    for scene in SCENES:
        values = (format_ratio(ratios[scene][index]) for index in range(2) for ratios in devices.values())
        print(f'| {scene} | ' + ' | '.join(values) + ' |')


def print_summary(title, devices, panels=PANELS):
    for index, panel in enumerate(panels):
        for name, ratios in devices.items():
            values = [ratio[index] for ratio in ratios.values() if ratio[index] is not None]
            median = format_ratio(statistics.median(values)) if values else '–'
            print(f'{title}. {panel}, {name}: faster in {sum(value > 1 for value in values)} of {len(values)}, median {median}')


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--cpu', action='store_true', help='read pixels reports as NAME=PATH:THREADS')
    parser.add_argument('reports', nargs='+', metavar='NAME=PATH', help='one to three named reports')
    args = parser.parse_args()
    if len(args.reports) > len(COLORS):
        parser.error('expected at most three reports')

    reports, exact, single_thread = {}, {}, []
    for argument in args.reports:
        name, _, spec = argument.partition('=')
        name = name.strip()
        if not name or not name.isprintable() or not spec:
            parser.error(f'expected NAME=PATH, got {argument!r}')
        try:
            if args.cpu:
                path, _, count = spec.rpartition(':')
                if not path or not count.isdecimal() or int(count) < 2:
                    parser.error('expected NAME=PATH:THREADS with a thread count of at least 2')
                threads = int(count)
                ratios = read_cpu_ratios(path, threads)
                suffix = f' ({threads} threads)'
                name = name.removesuffix(suffix)
                single_thread.append(f'{name} (1 thread)')
                name += suffix
            else:
                ratios = read_ratios(spec)
                if not any(same or changed for same, changed in ratios.values()):
                    parser.error(f'no comparable GPU frames in {spec}')
                exact[name] = read_ratios(spec, MOST_EXACT)
        except (ValueError, OSError) as error:
            parser.error(f'{name}: {error}')
        if name in reports:
            parser.error(f'duplicate device: {name}')
        reports[name] = ratios

    panels = CPU_PANELS if args.cpu else PANELS
    output = Path(__file__).resolve().parents[2] / 'site' / 'img' / ('benchmarks-cpu.svg' if args.cpu else 'benchmarks.svg')
    try:
        output.write_text(draw(reports, panels, 75 if args.cpu else 110), encoding='utf-8')
    except OSError as error:
        parser.error(str(error))
    if args.cpu:
        print_table(reports, single_thread + list(reports))
        print_summary('CPU vs Skia (1 thread)', reports, panels)
    else:
        print_table(reports, [f'{name}, {kind}' for kind in ('same', 'changed') for name in reports])
        print_summary('The fastest Skia', reports)
        print_summary(MOST_EXACT, exact)


if __name__ == '__main__':
    main()
