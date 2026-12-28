---
uid: XenoAtom.Drawing
---

# Summary
Shapes, paths, colors, images and effects: everything to record a picture, and to draw it without a GPU.

# Remarks
A <xref:XenoAtom.Drawing.PictureRecorder> records a <xref:XenoAtom.Drawing.Picture>. A renderer draws it: <xref:XenoAtom.Drawing.BitmapRenderer> into memory, or <xref:XenoAtom.Drawing.Vulkan.VulkanRenderer> on the GPU.

| For | Begin with | Guide |
| :--- | :--- | :--- |
| Shapes, clips and pictures | <xref:XenoAtom.Drawing.PictureRecorder>, <xref:XenoAtom.Drawing.Picture> | [Shapes and pictures](https://xenoatom.github.io/drawing/docs/drawing/) |
| Points, rectangles and matrices | <xref:XenoAtom.Drawing.PointF64>, <xref:XenoAtom.Drawing.RectF64>, <xref:XenoAtom.Drawing.RoundedRectF64>, <xref:XenoAtom.Drawing.Matrix3x2F64>, <xref:XenoAtom.Drawing.MatrixPartsF64> | [Geometry and colors](https://xenoatom.github.io/drawing/docs/primitives/) |
| Colors | <xref:XenoAtom.Drawing.Color>, <xref:XenoAtom.Drawing.Colors>, <xref:XenoAtom.Drawing.ColorComponents> | [Geometry and colors](https://xenoatom.github.io/drawing/docs/primitives/) |
| Paths and strokes | <xref:XenoAtom.Drawing.GeometryPath>, <xref:XenoAtom.Drawing.PathBuilder>, <xref:XenoAtom.Drawing.Stroke>, <xref:XenoAtom.Drawing.PathMeasure> | [Paths and strokes](https://xenoatom.github.io/drawing/docs/paths/) |
| Paints | <xref:XenoAtom.Drawing.Paint>, <xref:XenoAtom.Drawing.LinearGradient>, <xref:XenoAtom.Drawing.RadialGradient>, <xref:XenoAtom.Drawing.SweepGradient>, <xref:XenoAtom.Drawing.ImagePattern> | [Paints and gradients](https://xenoatom.github.io/drawing/docs/paints/) |
| Layers and blend modes | <xref:XenoAtom.Drawing.LayerOptions>, <xref:XenoAtom.Drawing.BlendMode> | [Layers and blending](https://xenoatom.github.io/drawing/docs/layers/) |
| Shadows, glass and filters | <xref:XenoAtom.Drawing.Shadow>, <xref:XenoAtom.Drawing.Backdrop>, <xref:XenoAtom.Drawing.LayerFilter> | [Shadows and filters](https://xenoatom.github.io/drawing/docs/effects/) |
| Planes with perspective | <xref:XenoAtom.Drawing.Matrix4x4F64>, <xref:XenoAtom.Drawing.PlaneOptions> | [Planes in 3D](https://xenoatom.github.io/drawing/docs/planes/) |
| Images | <xref:XenoAtom.Drawing.Bitmap>, <xref:XenoAtom.Drawing.ImageOptions>, <xref:XenoAtom.Drawing.PictureImage> | [Drawing images](https://xenoatom.github.io/drawing/docs/images/) |
| Files of images | <xref:XenoAtom.Drawing.BitmapDecoder>, <xref:XenoAtom.Drawing.BitmapDecodeOptions>, <xref:XenoAtom.Drawing.BitmapEncodeOptions> | [Image files](https://xenoatom.github.io/drawing/docs/image-files/) |
| Images that change | <xref:XenoAtom.Drawing.WritableBitmap>, <xref:XenoAtom.Drawing.ImageSlot>, <xref:XenoAtom.Drawing.VideoConverter> | [Images that change](https://xenoatom.github.io/drawing/docs/live-images/) |
| Pixels that stay | <xref:XenoAtom.Drawing.DrawingSurface>, <xref:XenoAtom.Drawing.SurfaceSnapshot> | [Surfaces](https://xenoatom.github.io/drawing/docs/surfaces/) |
| Rendering | <xref:XenoAtom.Drawing.RenderOptions>, <xref:XenoAtom.Drawing.RenderResult>, <xref:XenoAtom.Drawing.BitmapRenderer> | [From a picture to pixels](https://xenoatom.github.io/drawing/docs/rendering/) |
| Parts of a window | <xref:XenoAtom.Drawing.RedrawHistory>, <xref:XenoAtom.Drawing.PixelArea> | [Drawing only what changed](https://xenoatom.github.io/drawing/docs/redraw/) |
| Glyphs of your own text engine | <xref:XenoAtom.Drawing.GlyphRun>, <xref:XenoAtom.Drawing.GlyphSpan>, <xref:XenoAtom.Drawing.GlyphSource> | [Your own text engine](https://xenoatom.github.io/drawing/docs/text-lines/) |
| What is in a picture | <xref:XenoAtom.Drawing.PictureReader>, <xref:XenoAtom.Drawing.VisibleImages> | [Reading and sending pictures](https://xenoatom.github.io/drawing/docs/reading/) |
| Pictures for another process | <xref:XenoAtom.Drawing.PictureWriter>, <xref:XenoAtom.Drawing.PictureLoader> | [Send a picture to another process](https://xenoatom.github.io/drawing/docs/reading/#send-a-picture-to-another-process) |

The types come from two packages. `XenoAtom.Drawing.Primitives` has the geometry, the colors, the paths and the strokes. `XenoAtom.Drawing` has the rest, and brings the first one with it.
