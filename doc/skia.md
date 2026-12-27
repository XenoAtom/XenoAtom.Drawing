# Coming from Skia

Where to find the features of Skia in this library, and which ones it leaves out. The largest difference: a [recorder](drawing.md) takes the whole frame first, and then a renderer draws it. There is no canvas with a state, so there is nothing to save and to restore.

## What is there

| Skia | Here |
| :--- | :--- |
| `SkCanvas`, `SkPictureRecorder`, `SkPicture` | `PictureRecorder` and `Picture`, see [Drawing](drawing.md) |
| `concat`, `translate`, `scale` | The matrix is a parameter of each call |
| `clipRect`, `clipRRect`, `clipPath` | `Clip`, and `ClipOut` for `SkClipOp::kDifference`. A clip ends with its `using` |
| `SkPaint::setAntiAlias(false)` | [`SharpEdges`](drawing.md#sharp-edges), a scope. The same pixels, but a stroke is never thinner than one |
| `saveLayer` | `Layer` with `LayerOptions`, see [Layers](layers.md) |
| `saveLayer` with a backdrop | `LayerOptions.BackdropFilter`, see [Glass in a layer](effects.md#glass-in-a-layer), or `DrawBackdrop` if no layer is needed |
| `SkBlendMode` | `LayerOptions.BlendMode`. The GPU mostly draws a single shape [without a layer](layers.md#what-a-layer-costs) |
| `SkPaint` | `Paint`: a color, a gradient or an image. The stroke is a value of its own, `Stroke` |
| `SkGradientShader` | `LinearGradient`, `RadialGradient` for one or two circles, and `SweepGradient`, see [Paints](paints.md) |
| `SkTileMode` | `GradientSpread` for gradients, and `ImageTile` for images |
| `SkImage::makeShader` | `ImagePattern` |
| `drawImageRect`, `drawImageNine` | `DrawImage` with `ImageOptions.Source` and `ImageOptions.NineSliceCenter` |
| `SkSamplingOptions` | `ImageFilter`, see [Filters](images.md#filters) |
| `SkColorFilters::Matrix` | `LayerOptions.ColorMatrix`, with the 20 numbers in the same order |
| `SkLumaColorFilter` for a mask | `LayerOptions.IsLuminanceMask` |
| `SkColorFilters::Blend` with `kSrcIn` | `LayerOptions.TintColor` |
| `SkImageFilters::Blur`, `SkMaskFilter::MakeBlur` | `LayerOptions.Blur`, see [Effects](effects.md) |
| `SkImageFilters::DropShadow` | `DrawShadow` for a rectangle, and a [`DropShadowFilter`](effects.md#shadows-of-any-shape) for all else |
| `SkImageFilters::Compose`, and the `input` of an image filter | The [`Input`](effects.md#several-steps) of a step |
| `SkImageFilters::Blend`, `Arithmetic`, `Merge`, `Offset` and `Crop` | Steps that [read others](effects.md#more-than-one-picture): `BlendFilter`, `ArithmeticFilter`, `MergeFilter`, `OffsetFilter` and `CropFilter` |
| `SkImageFilters::Dilate`, `Erode`, `DisplacementMap`, `Tile` and the lights, `SkShaders::MakeFractalNoise` and `MakeTurbulence` | [Steps](effects.md#surfaces-waves-and-outlines) too: `MorphologyFilter`, `DisplacementFilter`, `TileFilter`, `DiffuseLightFilter`, `SpecularLightFilter` and `NoiseFilter` |
| `SkImageFilters::Picture` and `Image` | A [`PictureFilter`](effects.md#surfaces-waves-and-outlines), whose picture can draw an image |
| `SkImageFilters::MatrixConvolution` | A `ConvolutionFilter`, whose factors come in the opposite order, as in SVG |
| `SkTableColorFilter`, and a crop rectangle | A `ColorCurveFilter`, and the `Region` of a step |
| `SkPath`, `SkPathBuilder`, `SkParsePath` | `GeometryPath`, `PathBuilder`, `GeometryPath.Parse` and `ToSvgString`, see [Paths](paths.md) |
| A path that is new in each frame | `Fill`, `Stroke` and `Clip` with the `PathBuilder`, see [Shapes](drawing.md#shapes) |
| `SkPathMeasure`, `SkTrimPathEffect` | `PathMeasure`, with `GetPart` for a part of a path |
| `SkDashPathEffect` | `Stroke.Dashes` |
| `SkCodec` | `Bitmap.Load` for one image, and `BitmapDecoder` for [animations](image-files.md#animations) and [files that arrive in parts](image-files.md#files-that-arrive-in-parts). An `IBitmapCodec` adds [other formats](image-files.md#other-formats) |
| `SkPngEncoder`, `SkJpegEncoder` | `Bitmap.Save` and `Encode` |
| `SkFontMgr`, `SkTypeface`, `SkFont` | `FontCollection`, `FontFace` and `Font`, also with the axes of variable fonts, see [Fonts](fonts.md) |
| `SkParagraph`, `SkShaper` | `TextLayoutBuilder` and `TextLayout`, see [Text](text.md) |
| `drawTextBlob`, `drawGlyphs` | `DrawGlyphs` with a `GlyphRun`. In the place of an `SkRSXform`, it has a position and a `GlyphRotation` for each glyph |
| `SkFont::getPath` | `PathBuilder.AddGlyphs` |
| Text for the subpixels of a screen | `RenderOptions.SubpixelOrder`, see [Text for LCD screens](rendering.md#text-for-lcd-screens) |
| A texture of the program as an image | `TextureImage`, see [Textures of the application](vulkan.md#textures-of-the-application) |
| `SkPaint::setDither` | Nothing to set: gradients and blurs have [no bands](paints.md#no-bands) |

## What is different

- **Colors are mixed in linear light**, and Skia mixes the numbers of sRGB unless its target has another color space. So transparent shapes and smooth edges look a little different. `BlendSpace.EncodedSrgb` mixes the numbers of sRGB.
- **`kPremul_SkAlphaType` is `BitmapAlpha.PremultipliedEncoded`.** Skia multiplies the numbers that are [already encoded](images.md#pixels-of-other-libraries).
- **Gradients are mixed in Oklab.** With `ColorSpace.EncodedSrgb`, they have the colors that Skia gives them, if the alpha stays the same or Skia mixes with `kInterpolateColorsInPremul_Flag`. Without this flag, set `IsAlphaSeparate`.
- **A stroke with a width of 0 draws nothing.** In Skia, it is a line of one pixel with any matrix. For this, give the matrix to [the path alone](paths.md#strokes), with a width of 1.
- **`BlendMode` has no `kModulate`.** `Multiply` is the same where both pictures are opaque.
- **The `Blur`, `ColorMatrix` and `TintColor` of a layer always come in this order.** For another order, or for more steps, use a [`Filter`](effects.md#several-steps).

## What is left out

| In Skia | Why, and what to do |
| :--- | :--- |
| Shaders of the program (`SkRuntimeEffect`) | A picture is data that any renderer can draw, also one without a GPU. Draw with your own shader into a texture, and show it with `TextureImage` |
| Matrices with perspective (`SkM44`) | The edges of shapes, the text and what stays on the GPU all need a matrix without it. Draw the picture into a texture, and turn this one in space |
| Meshes (`drawVertices`, `drawPatch`) | They belong to a 3D engine, which can share its texture |
| Boolean operations on paths | They are for a design tool, and not for an interface. To draw what two shapes share, or one without the other, use `Clip` and `ClipOut`, and for what any of them covers, a `Clip` with [several shapes](drawing.md#a-clip-by-several-shapes) |
| Path effects other than dashes and parts | Build the path itself. `PathMeasure.TryGetPoint` gives a place on it and its direction, also for text along a path |
| Players for animations (`SkAnimatedImage`, Skottie) | The clock belongs to the program. `BitmapDecoder` gives the frames of [animated files](image-files.md#animations), and a program can draw each frame itself |
| SVG files, PDF, and pictures in files | This library draws, and reads no documents. It does read and write the text of an SVG path |
| Drawing without smooth edges | A rectangle on whole pixels is sharp in any case |
