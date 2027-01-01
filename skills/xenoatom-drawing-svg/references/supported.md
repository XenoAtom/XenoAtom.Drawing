# What is supported

| Drawn | Left out |
| :--- | :--- |
| `path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon` | `foreignObject` |
| Strokes with dashes, joins, caps, markers, `paint-order` | |
| `linearGradient`, `radialGradient`, `pattern` | Mesh gradients |
| `clipPath`, `mask`, `opacity`, blend modes | |
| `text`, `tspan`, fonts by name | `textPath`, vertical text, fonts in the file |
| All filter primitives | `BackgroundImage`, `FillPaint`, `StrokePaint` as an input |
| `use`, `symbol`, `switch`, `image`, nested `svg` | Links to other SVG files |
| `<style>` with simple selectors, classes, ids | `@media` and other `@` rules, `:first-child` and similar |
| `calc()`, `min()`, `max()`, `clamp()`, `var()` | `vw`, `vh` |
| `oklch()`, `lab()`, `color()` and all named colors | `color-mix()` |
| `transform` as an attribute and in a style | 3D transforms |
| The still image of the file | `animate`, `script`, `:hover` |

Ask the file instead of guessing:

```csharp
SvgPicture map = SvgPicture.Load("map.svg");
foreach (SvgOmission omission in map.Omissions)
{
    Console.WriteLine($"line {omission.Line}: {omission.Feature}");
}
```

In a build or a test, fail when `map.Omissions.Length > 0`. Then you learn of it before your users do.

## Repair a file

| Left out | Change the file |
| :--- | :--- |
| `textPath`, vertical text, fonts in the file | Convert the text to paths |
| Animations | Save the frame that you want, or animate in code |
| `:nth-child` and similar | Inline the styles, for example with SVGO (`inlineStyles`) |
| `@media (prefers-color-scheme)` | Two files, or `currentColor` |
| Links to symbols in another file | Put the symbols into the same file |

To animate parts, split the file: load each part as its own `SvgPicture`, and move their pictures with matrices.

To change a color or a number in a file, edit the text before `Parse`. The picture itself never changes.
