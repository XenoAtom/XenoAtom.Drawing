---
title: CSS, SVG and canvas
---
# CSS, SVG and canvas

Use these tables to find the drawing call once your [web engine](web-engine.md) has resolved the values.

## Boxes and images

| CSS | Drawing |
| :--- | :--- |
| `background-color` | `FillRect` or `FillRoundedRect` |
| `background-image` | `DrawImage` or a [gradient](paints.md), last background first |
| `background-size`, `background-position` | `ImagePattern.Transform`. Apply percentages to the space left after sizing |
| `background-repeat` | `ImagePattern.TileX` and `TileY`. For `round`, fit a whole number of tiles |
| `background-clip: text` | `DrawGlyphs` with a paint, or a mask for the whole group |
| `border-radius` | `RoundedRectF64` with the radii of the four corners |
| `border` | `ClipOut` the inner box and fill the outer box |
| `border-color` with different sides | Draw the sides in an `IsSeamless` layer |
| `border-style: dashed` | `Stroke.Dashes` and `DashOffset` |
| `border-style: dotted` | `Stroke` with `LineCap.Round` and a zero dash followed by a gap |
| `border-image` | `ImageOptions.NineSliceCenter` for stretch, `ImagePattern.Source` for repeating edges |
| `box-shadow` | `DrawShadow` inside `ClipOut` of the box. For `inset` use `IsInner` on the padding box |
| `overflow: hidden` | `Clip` around the content. Use `IsCutOnce` at shared round edges |
| `object-fit`, `object-position` | `DrawImage` with the destination you computed and `ImageOptions.Source` for a crop |
| `image-rendering: pixelated` | `ImageFilter.Pixelated` |
| `cross-fade()` | `Layer(1)` around the images. Add their shares with `BlendMode.Plus` |

![Borders, repeating edges, a tinted icon, two image filters, clips and strokes](../img/gallery/web-shapes.png)

To center a dash at each corner, fit a whole number of periods to the side. Start halfway through a dash.

```csharp
double length = 150;
double width = 4;
double period = length / Math.Max(1, Math.Round(length / (6 * width)));
var dashes = new Stroke(width) { Dashes = [period / 2, period / 2], DashOffset = period / 4 };
recorder.StrokeLine(new(0, 2), new(length, 2), dashes, Colors.Teal);
```

## Colors and gradients

| CSS | Drawing |
| :--- | :--- |
| `color-mix()` | `ColorComponents.Lerp` with the space and `HueDirection` |
| `linear-gradient()` | `LinearGradient` between the ends of the gradient line |
| `radial-gradient()` | `RadialGradient`. Scale with `Transform` for an ellipse |
| `conic-gradient()` | `SweepGradient`. Subtract a quarter turn from the CSS angle |
| `repeating-linear-gradient()`, `repeating-radial-gradient()` | Normalize stops to one period and set `GradientSpread.Repeat` |
| Color hint | `GradientStop.MiddleOffset` at the absolute offset of the half mix |
| `in oklch longer hue` | `Interpolation = ColorSpace.Oklch` and `HueDirection = HueDirection.Longer` |
| `dynamic-range-limit` | Convert stops above white to a ratio for `ImageOptions.MaxHeadroom` |

## Groups and transforms

| CSS | Drawing |
| :--- | :--- |
| `opacity`, `mix-blend-mode` | `LayerOptions.Opacity` and `BlendMode` |
| `isolation: isolate` | `Layer(1)` |
| `mask-image` | Draw the mask last in a `DestinationIn` layer inside an isolated group |
| `mask-mode: luminance` | `IsLuminanceMask` when the frame uses the desired color space |
| `mask-composite` | From the bottom up, `SourceOver`, `SourceOut`, `SourceIn` or `Xor` for add, subtract, intersect or exclude |
| `transform`, `transform-origin` | Multiply `Matrix3x2F64` values in reverse CSS list order around the pivot |
| `perspective`, `backface-visibility: hidden` | `Plane` with a `Matrix4x4F64` and `PlaneOptions.IsBackHidden` |
| `transform-style: preserve-3d` | Put sibling [planes](planes.md) directly inside `Space()` |
| `offset-path`, `offset-distance`, `offset-rotate` | `PathMeasure.TryGetPoint` gives a point and a direction |
| `animation`, `transition` | Change the matrix, layer opacity or `FilterChange` values at each frame |
| Interpolation of `matrix()` | [`MatrixPartsF64.Lerp`](primitives.md#animate-a-matrix), equal to CSS for matrices without a skew |

## Filters

| CSS or SVG | Drawing |
| :--- | :--- |
| `filter` | Chain steps with `Input`. Give the last to `LayerOptions.Filter` |
| `color-interpolation-filters` | Set `BlendSpace` on each step. SVG defaults to linear light |
| `backdrop-filter` | `BackdropFilter` and `BackdropArea`. Use `ImageTile.Mirror` for blur edges |
| `blur(8px)`, `feGaussianBlur` with `stdDeviation="8"` | `new BlurFilter(16)`, twice the standard deviation |
| `drop-shadow()`, `feDropShadow` | `DropShadowFilter`. Double the blur here too |
| `box-shadow`, `text-shadow`, canvas `shadowBlur` | Use the blur length as given |
| `brightness()`, `contrast()`, `sepia()`, `feColorMatrix` | `ColorMatrixFilter` with a `ColorMatrix` |
| `SourceGraphic`, `SourceAlpha` | `LayerFilter.Source`, or apply `ColorMatrix.AlphaOnly` to it |
| `feImage`, `feFlood` | `PictureFilter`, `FloodFilter` |
| `feBlend`, `feComposite` | `BlendFilter` or `ArithmeticFilter` with `in2` below |
| `feMerge`, `feOffset`, `feTile` | `MergeFilter`, `OffsetFilter`, `TileFilter` |
| `feComponentTransfer`, `feMorphology` | `ColorCurveFilter`, `MorphologyFilter` |
| `feConvolveMatrix` | `ConvolutionFilter` in SVG order. See [sample spacing](known-issues.md) |
| `feDisplacementMap` | `new DisplacementFilter(map, scale) { Input = image }` |
| `feTurbulence` | `NoiseFilter` with `IsStitched` for tiles |
| `feDiffuseLighting`, `feSpecularLighting` | `DiffuseLightFilter` or `SpecularLightFilter` with a `LightSource` |

## Fonts and lines

| CSS | Drawing |
| :--- | :--- |
| `@font-face` | `FontStyleRange.FindBest`, then [FontFace.Load](fonts.md) |
| `font-weight`, `font-style`, `font-stretch` | `FontStyle` and `face.GetVariations(style)` |
| `font-synthesis` | `face.StyleRange.GetSynthesis(style)` |
| `font-variation-settings`, `font-feature-settings` | `FontOptions.Variations` and `Features` |
| `font-palette` | `FontOptions.Palette` and `PaletteColors` |
| `vertical-align`, `line-height` | `Font.GetBaseline` and `Font.Metrics` |
| `direction`, `unicode-bidi` | `TextAnalysis.GetLevels`, `ApplyLineRules` and `GetVisualOrder` |
| `writing-mode`, `text-orientation` | `GetUprights` and [vertical shaping](text-lines.md#vertical-lines) |
| `line-break`, `word-break` | `LineBreakOptions.Strictness` and `WordBreak` |
| `overflow-wrap: anywhere` | Try `TextBoundaries.Line` first, then `Character` if nothing fits |
| `letter-spacing`, `word-spacing`, `text-align: justify` | Adjust `CopyAdvances` and pass the result to `CreateRun` |
| `text-decoration-skip-ink` | `GlyphRun.GetInk` finds the gaps in an underline |
| `::selection`, `caret-color` | `TextLayout.GetSelection` and `GetCaret`, or `ShapedText.GetOffset` |

## SVG

For a whole file, use [XenoAtom.Drawing.Svg](svg.md). These are the calls for an engine of your own.

| SVG | Drawing |
| :--- | :--- |
| `path`, `d` | `GeometryPath.TryParse` reads the valid part |
| `viewBox` | `Matrix3x2F64.CreateFromRects` after fitting the viewport |
| `fill-rule`, `fill-opacity` | `FillRule` and `Paint.MultiplyOpacity` |
| `stroke-linecap`, `stroke-linejoin`, `stroke-dasharray` | `Stroke.Cap`, `Join` and `Dashes` |
| `vector-effect="non-scaling-stroke"` | `recorder.Stroke(path, matrix, stroke, paint)` transforms only the path |
| `marker` | `Draw` the marker picture at each vertex with its rotation |
| `shape-rendering="crispEdges"` | `SharpEdges()` |
| `linearGradient`, `radialGradient` | `IsAlphaSeparate = true`. Set `Interpolation` from `color-interpolation` |
| `pattern` | Repeat a `PictureImage` with `ImagePattern` |
| `clipPath` | One `Clip` with several `ClipShape` values for a union |
| `textPath` | [Place glyphs along a path](text.md#text-along-a-path). For SVG use the chord across each glyph for its direction |

## Canvas 2D

| Canvas | Drawing |
| :--- | :--- |
| `getContext("2d")` | `CreateSurface` with `BlendSpace.EncodedSrgb` or `BlendSpace.EncodedDisplayP3` |
| `alpha: false`, `colorType: "float16"` | `SurfaceOptions.IsOpaque`, `IsFloat16` |
| `save()`, `restore()` | Keep a stack of states and clips in the engine. Leave the current path out |
| `beginPath()`, `closePath()` | `PathBuilder.Clear` and `Close` |
| `quadraticCurveTo()`, `bezierCurveTo()` | `QuadraticTo` and `CubicTo` |
| `arc()`, `ellipse()` | `ArcAround` with a signed sweep |
| `Path2D.addPath()` | `PathBuilder.AddPath` with a matrix |
| `fill()`, `stroke()`, `clip()` | `Fill`, `Stroke`, `Clip`. Remove empty segments before stroking |
| `isPointInPath()`, `isPointInStroke()` | `Touches` and `StrokeTouches` in path coordinates |
| `miterLimit`, `setLineDash()` | `Stroke.MiterLimit` and `Dashes`. A canvas starts with a limit of 10, and `Stroke` with 4 |
| `fillRect()`, `strokeRect()`, `clearRect()` | `FillRect`, `StrokeRect`, `ClearRect` |
| `createLinearGradient()`, `createRadialGradient()` | `LinearGradient`, `RadialGradient`. Use `IsAlphaSeparate` and the canvas color space for all canvas gradients |
| `createConicGradient()` | `SweepGradient` with the canvas angle |
| `createPattern()` | `ImagePattern` with `Transform`, `TileX` and `TileY` |
| `globalCompositeOperation` | `LayerOptions.BlendMode`. Use `Source` for `copy` and `Plus` for `lighter` |
| `drawImage()` | `DrawImage` with `ReadsBesideSource`. First clip the source to the image, and shorten the destination by the same share. Use `Snapshot()` for a self-copy |
| `imageSmoothingEnabled = false` | `ImageFilter.Nearest` for enlargement |
| `fillText()`, `strokeText()` | `DrawGlyphs` or stroke the path from `PathBuilder.AddGlyphs` |
| `measureText()` | Sum advances for width. Use `GlyphRun.Bounds` for the ink |
| `getImageData()`, `putImageData()` | `BeginRead` and `CopyTo`, or `Write` on the [surface](surfaces.md) |
| `toBlob()`, `toDataURL()` | Read the pixels and call `Bitmap.Encode` |
