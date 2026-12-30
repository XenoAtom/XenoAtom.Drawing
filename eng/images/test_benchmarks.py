import itertools
import tempfile
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

import benchmarks


class BenchmarkTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.report = Path(folder.name) / 'report.txt'

    def test_gpu_compares_totals_and_keeps_partial_scenes(self):
        header = '| Scene | Changed | XenoAtom | Skia Ganesh | Skia Graphite, exact edges |\n'
        self.report.write_text('### The scenes: the GPU\n' + header +
                               '| Dashboard | nothing | 2 | 1 | 5 |\n'
                               '| Dashboard | all | 3 | 1 | 2 |\n'
                               '| Web game | what moves | 1 | 3 | - |\n'
                               '### The scenes: the processor\n' + header +
                               '| Dashboard | nothing | 1 | 6 | 3 |\n'
                               '| Web game | what moves | 1 | 1 | - |\n')
        ratios = benchmarks.read_ratios(self.report)
        self.assertEqual((7 / 3, None), ratios['Dashboard'])
        self.assertEqual((None, 2), ratios['Web game'])
        self.assertEqual((8 / 3, None), benchmarks.read_ratios(self.report, benchmarks.MOST_EXACT)['Dashboard'])

    def test_cpu_uses_requested_threads_and_only_same_encoded_frames(self):
        self.report.write_text('| Slanted blur | skia, 1 | Same | 6 |\n'
                               '| Slanted blur | encoded, 1 | Same | 4 |\n'
                               '| Slanted blur | encoded, 3 | Same | 2 |\n'
                               '| Slanted blur | encoded, 3 | Changed | 1 |\n'
                               '| Slanted blur | fast-encoded, 3 | Same | 1 |\n'
                               '| Map | skia, 1 | Same | 6 |\n'
                               '| Map | encoded, 1 | Same | 0.00 |\n'
                               '| Map | encoded, 3 | Same | 1 |\n')
        ratios = benchmarks.read_cpu_ratios(self.report, 3)
        self.assertEqual((1.5, 3), ratios['Slanted blur'])
        self.assertEqual((None, 6), ratios['Map'])
        with self.assertRaises(ValueError):
            benchmarks.read_cpu_ratios(self.report, 4)

    def test_ratio_format_distinguishes_a_narrow_win_from_a_tie(self):
        self.assertEqual('1.004×', benchmarks.format_ratio(0.479 / 0.477))
        self.assertEqual('1.00×', benchmarks.format_ratio(1))
        self.assertEqual('–', benchmarks.format_ratio(None))

    def test_chart_keeps_equal_and_extreme_values_in_separate_lanes(self):
        for count in (1, 2, 3):
            devices = {f'A & <{n}>': {'Map': (0.001, 500), 'Icons': (0.001, 500)} for n in range(count)}
            svg = ET.fromstring(benchmarks.draw(devices, max_tick=75))
            self.assertNotIn('100×', list(svg.itertext()))
            dots = [dot for dot in svg.findall('{*}circle') if len(dot)]
            self.assertEqual(4 * count, len(dots))
            self.assertIn('A & <0>', dots[0][0].text)
            for i, dot in enumerate(dots):
                start = 132 if i < 2 * count else 530
                self.assertTrue(start <= float(dot.get('cx')) <= start + 354)
            for a, b in itertools.combinations(dots, 2):
                if a.get('cx') == b.get('cx'):
                    self.assertGreaterEqual(abs(float(a.get('cy')) - float(b.get('cy'))),
                                            2 * float(a.get('r')) + float(a.get('stroke-width')))
