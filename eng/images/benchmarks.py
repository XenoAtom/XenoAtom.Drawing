#!/usr/bin/env python3
"""Draws the GPU and CPU charts of site/docs/benchmarks.md, and prints their tables.

    eng/images/benchmarks.py "Apple M4 Pro=m4.md" "GeForce RTX 4070=rtx.md" "Radeon RX 7600 XT=rx.md"
    eng/images/benchmarks.py --cpu "Apple M4 (10 threads)=m4-pixels.txt:10" "Ryzen 9 9950X (16 threads)=ryzen-pixels.txt:16"

For GPUs, a number is the time of the fastest of the three renderers of Skia, divided by ours. The time is the one of the processor and of the GPU together.
The last lines also compare with the most exact renderer of Skia. The other two take 4 samples for each pixel. A scene that is missing in a report has no dot
for this GPU, and does not count for its median.

For CPUs (--cpu), each panel compares Skia (one thread) against XenoAtom.Drawing in encoded sRGB with one thread and with all threads, on the same picture again.
"""

import math
import re
import statistics
import sys
from pathlib import Path

GROUPS = {
    'Interfaces': ['Dashboard', 'List', 'Editor', 'Page', 'Icons', 'Map', 'Moving shapes'],
    'Layers and effects': ['Cut pictures', 'Fading rows', 'Small groups', 'Nested layers', 'Blended cards', 'Shadows', 'Soft icons', 'Blurred window', 'Slanted blur', 'Glass cards'],
    'Web pages': ['Web article', 'Web shop', 'Web tables', 'Web feed', 'Web animations', 'Web game'],
}
CPU_GROUPS = {
    'Interfaces': ['Dashboard', 'List', 'Editor', 'Page', 'Icons', 'Map', 'Moving shapes'],
    'Layers and effects': ['Cut pictures', 'Fading rows', 'Small groups', 'Nested layers', 'Blended cards', 'Shadows', 'Soft icons', 'Blurred window', 'Glass cards', 'Seamless map'],
    'Web pages': ['Web article', 'Web shop', 'Web tables', 'Web feed', 'Web animations', 'Web game'],
}
PANELS = ['The same picture again', 'Everything changes or moves']
CPU_PANELS = ['One thread', 'All threads']
COLORS = ['#4649d6', '#e0672f', '#0f9b8e']  # Also apart for people who see fewer colors
INK, MUTED, LINE = '#1a2145', '#5f6888', '#e1e4f0'
OURS = 'XenoAtom'
MOST_EXACT = 'Skia Graphite, exact edges'


def read_table(text, heading):
    names, rows = None, {}
    for line in text.split(f'### {heading}\n', 1)[1].split('\n### ', 1)[0].splitlines():
        cells = [cell.strip() for cell in line.strip('|').split('|')]
        if not line.startswith('|') or cells[0].startswith('-'):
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
        times = {name: gpu[key][name] + processor[key][name] for name in gpu[key] if name in processor[key]}
        return min(time for name, time in times.items() if name.startswith(skia)) / times[OURS]

    return {scene: (ratio((scene, 'nothing')), ratio((scene, 'what moves' if (scene, 'what moves') in gpu else 'all'))) for scenes in GROUPS.values() for scene in scenes
            if (scene, 'nothing') in gpu}


def read_cpu_ratios(spec):
    """Reads `path:threads` produced by `pixels` and returns (1-thread, multi-thread) ratios vs Skia on the Same frame."""
    path_str, threads = spec.rsplit(':', 1)
    text = Path(path_str).read_text(encoding='utf-8')
    data = {}
    for line in text.splitlines():
        match = re.match(r'\|\s*([^|]+?)\s*\|\s*([^|]+?)\s*\|\s*([^|]+?)\s*\|\s*([\d.]+)', line)
        if match:
            data[match[1], match[2], match[3]] = float(match[4])
    result = {}
    for scenes in CPU_GROUPS.values():
        for scene in scenes:
            if (scene, 'skia, 1', 'Same') in data and (scene, 'encoded, 1', 'Same') in data and (scene, f'encoded, {threads}', 'Same') in data:
                skia = data[scene, 'skia, 1', 'Same']
                result[scene] = (skia / data[scene, 'encoded, 1', 'Same'], skia / data[scene, f'encoded, {threads}', 'Same'])
    return result


def draw(devices, groups=GROUPS, panels=PANELS, max_tick=110):
    width, left, gap, row, top = 900, 132, 44, 26, 104
    panel = (width - left - gap - 16) / 2
    low, high = math.log10(0.25), math.log10(max_tick)
    parts, y, labels, places = [], top, [], {}
    for group, scenes in groups.items():
        labels.append(f'<text x="0" y="{y + 16}" font-weight="600" fill="{INK}">{group}</text>')
        y += 26
        for scene in scenes:
            places[scene] = y + row / 2
            labels.append(f'<text x="{left - 12}" y="{y + row / 2 + 4.5}" text-anchor="end" fill="{MUTED}">{scene}</text>')
            y += row
        y += 14
    bottom = y - 8

    def x_of(index, value):
        return left + index * (panel + gap) + panel * (math.log10(value) - low) / (high - low)

    ticks = [(0.25, '¼'), (0.5, '½'), (1, '1'), (2, '2'), (5, '5'), (10, '10'), (20, '20'), (50, '50'), (100, '100')]
    ticks = [(v, name) for v, name in ticks if v <= max_tick]
    lane_center = (len(devices) - 1) / 2
    for index, title in enumerate(panels):
        start, one = x_of(index, 0.25), x_of(index, 1)
        parts.append(f'<text x="{start:.1f}" y="60" font-size="15" font-weight="600" fill="{INK}">{title}</text>')
        parts.append(f'<rect x="{start:.1f}" y="{top - 4}" width="{one - start:.1f}" height="{bottom - top + 4}" fill="#f4f5fb"/>')
        for value, name in ticks:
            x = x_of(index, value)
            parts.append(f'<path d="M{x:.1f} {top - 4}V{bottom}" stroke="{MUTED if value == 1 else LINE}" stroke-width="{1.25 if value == 1 else 1}"/>')
            parts.append(f'<text x="{x:.1f}" y="{top - 12}" text-anchor="middle" font-size="12" fill="{MUTED}">{name}×</text>')
        for scene, y in places.items():
            for lane, ((name, ratios), color) in enumerate(zip(devices.items(), COLORS)):  # Separate lanes, so no dot hides another one
                if scene not in ratios:
                    continue
                value = ratios[scene][index]
                parts.append(f'<circle cx="{x_of(index, value):.1f}" cy="{y + 6 * (lane - lane_center):.1f}" r="5" fill="{color}" stroke="#fff" stroke-width="1.5"><title>{scene}, {name}: {value:.2f}×</title></circle>')
        parts.append(f'<text x="{start + 4:.1f}" y="{bottom + 18}" font-size="12" fill="{MUTED}">Skia is faster</text>')
        parts.append(f'<text x="{one + 6:.1f}" y="{bottom + 18}" font-size="12" fill="{MUTED}">XenoAtom.Drawing is faster</text>')
    legend = []
    x = left
    for name, color in zip(devices, COLORS):
        legend.append(f'<circle cx="{x + 6}" cy="20" r="5.5" fill="{color}"/><text x="{x + 18}" y="24.5" fill="{INK}">{name}</text>')
        x += 40 + 7.6 * len(name)
    height = bottom + 30
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="-20 -16 {width + 40} {height + 28:.0f}" font-family="system-ui, -apple-system, Segoe UI, sans-serif" font-size="13">\n'
            f'<rect x="-20" y="-16" width="{width + 40}" height="{height + 28:.0f}" rx="18" fill="#fff"/>\n' + '\n'.join(legend + parts + labels) + '\n</svg>\n')


def print_table(devices, groups=GROUPS, kinds=('same', 'changed')):
    names = list(devices)
    print('| Scene | ' + ' | '.join(f'{name}, {kind}' for kind in kinds for name in names) + ' |')
    print('| :--- |' + ' ---: |' * 2 * len(names))
    for scene in [scene for scenes in groups.values() for scene in scenes]:
        print(f'| {scene} | ' + ' | '.join(f'{devices[name][scene][index]:.2f}×' if scene in devices[name] else '–' for index in range(2) for name in names) + ' |')


def print_summary(title, devices, panels=PANELS):
    for index, panel in enumerate(panels):
        for name, ratios in devices.items():
            values = [ratio[index] for ratio in ratios.values()]
            print(f'{title}. {panel}, {name}: faster in {sum(value > 1 for value in values)} of {len(values)}, median {statistics.median(values):.2f}×')


if sys.argv[1:2] == ['--cpu']:
    paths = dict(argument.split('=', 1) for argument in sys.argv[2:])
    if not (1 <= len(paths) <= len(COLORS)):
        sys.exit(__doc__)
    reports = {name: read_cpu_ratios(spec) for name, spec in paths.items()}
    output = Path(__file__).resolve().parents[2] / 'site' / 'img' / 'benchmarks-cpu.svg'
    output.write_text(draw(reports, groups=CPU_GROUPS, panels=CPU_PANELS, max_tick=75), encoding='utf-8')
    print_table(reports, groups=CPU_GROUPS, kinds=('1 thread', 'all threads'))
    print_summary('CPU vs Skia (1 thread)', reports, panels=CPU_PANELS)
else:
    paths = dict(argument.split('=', 1) for argument in sys.argv[1:])
    if len(paths) != len(COLORS):
        sys.exit(__doc__)
    reports = {name: read_ratios(path) for name, path in paths.items()}
    output = Path(__file__).resolve().parents[2] / 'site' / 'img' / 'benchmarks.svg'
    output.write_text(draw(reports), encoding='utf-8')
    print_table(reports)
    print_summary('The fastest Skia', reports)
    print_summary(MOST_EXACT, {name: read_ratios(path, MOST_EXACT) for name, path in paths.items()})
