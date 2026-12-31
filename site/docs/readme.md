---
title: User guide
---
# User guide

XenoAtom.Drawing draws shapes, text and images in .NET. You record a picture, and a renderer turns it into pixels: on the GPU with Vulkan or Metal, or on the processor.

1. A `PictureRecorder` takes your shapes, text and images.
2. It produces a `Picture` that never changes.
3. A `VulkanRenderer` or a `MetalRenderer` draws the picture into a window or a texture. A `BitmapRenderer` draws it into memory.

Both renderers draw the same picture, so you can choose one now and add the other later.

## Start here

1. [Getting started](getting-started.md): the packages, a first picture, and a window.
2. [Shapes and pictures](drawing.md): what a recorder can draw, clips, and pictures that you use again.
3. [Geometry and colors](primitives.md): rectangles, matrices and colors.
4. [Text](text.md): one line, a paragraph, or an editor.
5. [From a picture to pixels](rendering.md): the scale of the screen, the background, and how colors mix.

The [gallery](../gallery.md) has a picture of each feature, with a link to its code.

## Four things to know

They are different from many other libraries:

- **A rectangle has four edges:** left, top, right, bottom. Use `RectF64.FromSize` for a width and a height.
- **There is no current state.** Each call takes its own paint and matrix. You do not save or restore state.
- **Colors mix as light does.** Transparent shapes look a little different than in a browser. [One option](rendering.md) changes this.
- **Rotations are in radians**, and they turn clockwise on the screen. The hue of a color is in degrees.

## If you know another library

[From Skia or System.Drawing](migration.md) lists the classes that you know, and what they are called here.
