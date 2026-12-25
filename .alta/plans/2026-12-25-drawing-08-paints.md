---
title: "Drawing 8: paints, clips, layers and effects"
status: draft
created: 2026-12-25
summary: Gradients, clips by any path without seams, layers with opacity and all CSS blend modes, masks, shadows, blur and color filters, scheduled over the whole frame.
---

# Drawing 8: paints, clips, layers and effects

Read [the overview](2026-12-25-drawing-00-overview.md) first. It needs plan 4, and works beside plans 6 and 7: merge often.

## Gradients

Linear, radial (two circles, as SVG and Canvas have them), sweep. Any number of stops, spread modes pad, repeat and reflect, a transform of their own. Interpolation in linear light, encoded sRGB or Oklab: the paint says which one, and **the default is Oklab or encoded sRGB, not linear light**, because a gradient in linear light looks uneven. Decide with pictures, and write the reason into the docs. Dithering against bands on 8-bit targets.

Two stops are computed in the shader, more stops come from rows in one texture that is shared by all gradients.

## Clips

- A rectangle and a rounded rectangle cost no extra surface (plan 4 has them).
- **Any path:** compare the tiles of the clip and of the shape on the CPU. Outside is dropped, inside needs no clip. Only where both have edges in a tile does the shader look at both.
- **The trap:** multiplying the coverage of a shape with that of its clip is wrong where they share an edge. Measured on a circle that is clipped by itself: 33 of 255 wrong on average. So: drop the clip when it has the same outline or contains the shape, and use masks of samples with a bitwise AND where two outlines really meet.
- Nested clips, clips that exclude a shape, clips by text.

## Layers

`recorder.Layer(bounds, options)` with opacity, blend mode, mask and filters. Removed when it changes nothing: one shape with an opacity multiplies its paint. Layers come from a pool of textures, and one texture holds several small layers. The schedule draws layers before the target that uses them, so the target is not left and entered again.

## Blend modes

The Porter-Duff modes in the hardware. The 16 modes of CSS need the pixels below: copy only the area of the layer first. `VK_KHR_dynamic_rendering_local_read` is a later improvement, if the measurement asks for it. In linear light, the CSS modes look different from a browser: the docs show it, and encoded blending gives the look of the web.

## Effects

- **Shadows** of rectangles and rounded rectangles by a formula, without a layer, outside and inside. This is most of the shadows of an interface.
- **Blur** of a layer, with a quality that does not flicker when the radius is animated: a chain of smaller sizes. Blur of what is below (backdrop).
- Drop shadow of any shape, color matrix, opacity masks by alpha and by luminance.

## Steps

- [ ] Gradients, with golden images of the reference and a comparison with Skia.
- [ ] Clips by a path, with the case of the shared edge first as a test.
- [ ] The schedule for layers, the pool, opacity.
- [ ] Blend modes and masks.
- [ ] Shadows by formula, blur, backdrop blur, color matrix.
- [ ] Scenes with many clips and many layers join the scenes of plan 4. The number of changes of the render target per frame is part of their result.
- [ ] A list of the features of Skia (the readme of Strike2D has one): each is there, or refused with a reason in the docs.
- [ ] `doc/paints.md` and `doc/layers.md` with pictures, and the review.

## Not in this plan

Shaders written by users, 3D transforms with perspective, meshes. Leave no trap for them, but build nothing.
